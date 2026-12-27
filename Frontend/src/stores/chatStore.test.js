import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { watchEffect } from 'vue'

const api = vi.hoisted(() => ({
  createConversation: vi.fn(),
  deleteConversation: vi.fn(),
  getConversation: vi.fn(),
  listConversations: vi.fn(),
  renameConversation: vi.fn(),
  streamConversationMessage: vi.fn(),
}))

vi.mock('@/services/chatService', () => api)

const summary = (id, title = `Conversation ${id}`) => ({ id, title, createdAt: '2026-01-01T00:00:00Z', updatedAt: '2026-01-01T00:00:00Z' })
const details = (id, messages = []) => ({ ...summary(id), messages })

describe('persistent chat store', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    vi.resetAllMocks()
    api.streamConversationMessage.mockImplementation(async function* () {
      yield { type: 'message_saved', userMessageId: 'saved-user', assistantMessageId: 'saved-assistant' }
      yield { type: 'delta', content: 'A clear answer.' }
      yield { type: 'done' }
    })
    api.createConversation.mockImplementation(async (title) => ({ ...summary('created', title), title }))
    api.getConversation.mockImplementation(async (id) => details(id))
    api.listConversations.mockResolvedValue([])
    api.renameConversation.mockImplementation(async (id, title) => ({ id, title }))
    api.deleteConversation.mockResolvedValue(undefined)
  })

  it('loads and sorts conversation summaries by recent activity', async () => {
    const store = (await import('./chatStore')).useChatStore()
    api.listConversations.mockResolvedValue([
      { ...summary('old'), updatedAt: '2026-01-01T00:00:00Z' },
      { ...summary('new'), updatedAt: '2026-02-01T00:00:00Z' },
    ])
    await store.loadConversations()
    expect(store.conversations.map((item) => item.id)).toEqual(['new', 'old'])
    expect(store.loadingConversations).toBe(false)
  })

  it('creates a persisted conversation and activates its server ID', async () => {
    const store = (await import('./chatStore')).useChatStore()
    const created = await store.createConversation('New conversation')
    expect(api.createConversation).toHaveBeenCalledWith('New conversation')
    expect(store.activeConversationId).toBe('created')
    expect(created.messages).toEqual([])
  })

  it('uses a reactive created conversation when the first send creates it', async () => {
    const store = (await import('./chatStore')).useChatStore()
    const observed = []
    const stop = watchEffect(() => {
      const message = store.currentMessages.at(-1)
      if (message) observed.push(`${message.content}|${message.status}`)
    }, { flush: 'sync' })
    await store.sendMessage('First prompt')
    stop()
    expect(store.currentConversation.id).toBe('created')
    expect(store.currentMessages.at(-1)).toMatchObject({ content: 'A clear answer.', status: 'completed' })
    expect(observed).toContain('A clear answer.|completed')
  })

  it('opens and loads message history for an existing conversation', async () => {
    const store = (await import('./chatStore')).useChatStore()
    store.conversations = [summary('previous')]
    api.getConversation.mockResolvedValue(details('previous', [{ id: 'm1', role: 'user', content: 'Question', status: 'completed', sequenceNumber: 1 }]))
    await store.openConversation('previous')
    expect(api.getConversation).toHaveBeenCalledWith('previous')
    expect(store.currentMessages[0].content).toBe('Question')
    expect(store.currentMessages[0].role).toBe('user')
  })

  it('renames and resorts a conversation', async () => {
    const store = (await import('./chatStore')).useChatStore()
    store.conversations = [summary('one')]
    await store.renameConversation('one', 'Updated title')
    expect(api.renameConversation).toHaveBeenCalledWith('one', 'Updated title')
    expect(store.conversations[0].title).toBe('Updated title')
  })

  it('deletes a conversation and clears it when active', async () => {
    const store = (await import('./chatStore')).useChatStore()
    store.conversations = [summary('one'), summary('two')]
    store.activeConversationId = 'one'
    await store.deleteConversation('one')
    expect(api.deleteConversation).toHaveBeenCalledWith('one')
    expect(store.conversations.map((item) => item.id)).toEqual(['two'])
    expect(store.activeConversationId).toBeNull()
  })

  it('replaces temporary message IDs and applies stream deltas', async () => {
    const store = (await import('./chatStore')).useChatStore()
    store.conversations = [details('one')]
    store.activeConversationId = 'one'
    await store.sendMessage('Explain reactivity')
    expect(api.streamConversationMessage).toHaveBeenCalledWith('one', 'Explain reactivity', expect.any(AbortSignal), { mode: 'chat', documentIds: [], toolsEnabled: false })
    expect(store.currentMessages.map((message) => message.id)).toEqual(['saved-user', 'saved-assistant'])
    expect(store.currentMessages[1]).toMatchObject({ content: 'A clear answer.', status: 'completed' })
  })

  it('keeps stopped partial output and clears generating state', async () => {
    const store = (await import('./chatStore')).useChatStore()
    store.conversations = [details('one')]
    store.activeConversationId = 'one'
    let signalReady
    const waitingForAbort = new Promise((resolve) => { signalReady = resolve })
    api.streamConversationMessage.mockImplementation(async function* (_id, _content, signal) {
      yield { type: 'message_saved', userMessageId: 'saved-user', assistantMessageId: 'saved-assistant' }
      yield { type: 'delta', content: 'Partial' }
      await new Promise((resolve) => {
        signal.addEventListener('abort', resolve, { once: true })
        signalReady()
      })
    })
    const pending = store.sendMessage('Stop this')
    await waitingForAbort
    store.stopGeneration()
    await pending
    expect(store.currentMessages[1]).toMatchObject({ id: 'saved-assistant', content: 'Partial', status: 'cancelled' })
    expect(store.isGenerating).toBe(false)
  })

  it('keeps streamed output with its original conversation after switching', async () => {
    const store = (await import('./chatStore')).useChatStore()
    store.conversations = [details('one'), details('two')]
    store.activeConversationId = 'one'
    let release
    api.streamConversationMessage.mockImplementation(async function* () {
      yield { type: 'delta', content: 'first-' }
      await new Promise((resolve) => { release = resolve })
      yield { type: 'delta', content: 'only' }
      yield { type: 'done' }
    })
    const pending = store.sendMessage('Question for one')
    await Promise.resolve()
    await store.openConversation('two')
    release()
    await pending
    expect(store.conversations.find((item) => item.id === 'one').messages.at(-1).content).toBe('first-only')
    expect(store.conversations.find((item) => item.id === 'two').messages).toEqual([])
    expect(store.currentConversation.id).toBe('two')
  })

  it('does not reactivate a stopped conversation during background reconciliation', async () => {
    vi.useFakeTimers()
    try {
      const store = (await import('./chatStore')).useChatStore()
      store.conversations = [details('one'), details('two')]
      store.activeConversationId = 'one'
      let signalReady
      const waitingForAbort = new Promise((resolve) => { signalReady = resolve })
      api.streamConversationMessage.mockImplementation(async function* (_id, _content, signal) {
        yield { type: 'delta', content: 'Partial' }
        await new Promise((resolve) => {
          signal.addEventListener('abort', resolve, { once: true })
          signalReady()
        })
      })
      const pending = store.sendMessage('Stop in first chat')
      await waitingForAbort
      await store.openConversation('two')
      store.stopGeneration('one')
      await pending
      await vi.advanceTimersByTimeAsync(450)
      expect(store.activeConversationId).toBe('two')
    } finally {
      vi.useRealTimers()
    }
  })

  it('keeps local partial text if cancellation reconciliation sees an unfinished server message', async () => {
    vi.useFakeTimers()
    try {
      const store = (await import('./chatStore')).useChatStore()
      store.conversations = [details('one')]
      store.activeConversationId = 'one'
      api.getConversation.mockResolvedValue(details('one', [
        { id: 'saved-user', role: 'user', content: 'Question', status: 'completed', sequenceNumber: 1 },
        { id: 'saved-assistant', role: 'assistant', content: '', status: 'streaming', sequenceNumber: 2 },
      ]))
      let signalReady
      const waitingForAbort = new Promise((resolve) => { signalReady = resolve })
      api.streamConversationMessage.mockImplementation(async function* (_id, _content, signal) {
        yield { type: 'message_saved', userMessageId: 'saved-user', assistantMessageId: 'saved-assistant' }
        yield { type: 'delta', content: 'Keep this partial text' }
        await new Promise((resolve) => {
          signal.addEventListener('abort', resolve, { once: true })
          signalReady()
        })
      })
      const pending = store.sendMessage('Question')
      await waitingForAbort
      store.stopGeneration()
      await pending
      await vi.advanceTimersByTimeAsync(450)
      expect(store.currentMessages.at(-1)).toMatchObject({ content: 'Keep this partial text', status: 'cancelled' })
    } finally {
      vi.useRealTimers()
    }
  })

  it('publishes streamed text through Vue reactivity', async () => {
    const store = (await import('./chatStore')).useChatStore()
    store.conversations = [details('one')]
    store.activeConversationId = 'one'
    const observed = []
    const stop = watchEffect(() => {
      const message = store.currentMessages.at(-1)
      if (message) observed.push(`${message.content}|${message.status}`)
    }, { flush: 'sync' })
    await store.sendMessage('Watch this')
    stop()
    expect(observed).toContain('A clear answer.|completed')
  })

  it('surfaces API failures and does not leave a stream placeholder generating', async () => {
    const store = (await import('./chatStore')).useChatStore()
    store.conversations = [details('one')]
    store.activeConversationId = 'one'
    api.streamConversationMessage.mockImplementation(async function* () { throw new Error('API unavailable') })
    await store.sendMessage('Fail this')
    expect(store.error).toBe('API unavailable')
    expect(store.currentMessages.at(-1).status).toBe('failed')
    expect(store.isGenerating).toBe(false)
  })

  it('blocks document chat without a selected indexed document', async () => {
    const store = (await import('./chatStore')).useChatStore()
    store.chatMode = 'rag'
    await store.sendMessage('Use notes')
    expect(store.error).toContain('Select at least one')
    expect(api.streamConversationMessage).not.toHaveBeenCalled()
  })

  it('restores the conversation ID from the chat route', async () => {
    const { default: router } = await import('@/router')
    expect(router.resolve('/chat/restore-me').params.id).toBe('restore-me')
  })
})
