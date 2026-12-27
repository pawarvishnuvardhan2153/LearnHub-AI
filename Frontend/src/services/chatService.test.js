import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { useAuthStore } from '@/stores/authStore'
import { createConversation, getConversation, listConversations, parseSseStream, streamConversationMessage } from './chatService'

beforeEach(() => {
  setActivePinia(createPinia())
  const auth = useAuthStore()
  auth.accessToken = 'test-access-token'
  auth.currentUser = { id: 'user-1', email: 'test@example.com', role: 'User' }
})
afterEach(() => vi.unstubAllGlobals())

function stream(chunks) {
  const encoder = new TextEncoder()
  return new ReadableStream({ start(controller) { for (const chunk of chunks) controller.enqueue(encoder.encode(chunk)); controller.close() } })
}

function byteStream(chunks) {
  return new ReadableStream({ start(controller) { for (const chunk of chunks) controller.enqueue(chunk); controller.close() } })
}

async function collect(chunks) {
  const events = []
  for await (const event of parseSseStream(stream(chunks))) events.push(event)
  return events
}

describe('conversation API adapter', () => {
  it('normalizes PascalCase role and status values in conversation details', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => Response.json({
      Id: 'c1', Title: 'Stored', CreatedAt: '2026-01-01T00:00:00Z', UpdatedAt: '2026-01-02T00:00:00Z',
      Messages: [{ Id: 'm1', Role: 'ASSISTANT', Content: 'Answer', Status: 'COMPLETED', SequenceNumber: 2 }],
    })))
    await expect(getConversation('c1')).resolves.toMatchObject({ id: 'c1', messages: [{ id: 'm1', role: 'assistant', status: 'completed', sequenceNumber: 2 }] })
    vi.unstubAllGlobals()
  })

  it('supports array and wrapped conversation-list response formats', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => Response.json({ items: [{ id: 'c1', title: 'One' }] })))
    await expect(listConversations()).resolves.toMatchObject([{ id: 'c1', title: 'One' }])
    vi.unstubAllGlobals()
  })

  it('loads every page from the backend conversation list', async () => {
    const fetchMock = vi.fn(async (url) => {
      const page = new URL(url).searchParams.get('page')
      return page === '1'
        ? Response.json({ items: [{ id: 'c1', title: 'One' }, { id: 'c2', title: 'Two' }], page: 1, pageSize: 2, totalCount: 3 })
        : Response.json({ items: [{ id: 'c3', title: 'Three' }], page: 2, pageSize: 2, totalCount: 3 })
    })
    vi.stubGlobal('fetch', fetchMock)
    await expect(listConversations()).resolves.toMatchObject([{ id: 'c1' }, { id: 'c2' }, { id: 'c3' }])
    expect(fetchMock).toHaveBeenCalledTimes(2)
    vi.unstubAllGlobals()
  })

  it('posts only a title when creating a conversation', async () => {
    const fetchMock = vi.fn(async (_url, options) => Response.json({ id: 'created', title: JSON.parse(options.body).title }))
    vi.stubGlobal('fetch', fetchMock)
    await createConversation('A title')
    expect(fetchMock.mock.calls[0][0]).toContain('/api/conversations')
    expect(JSON.parse(fetchMock.mock.calls[0][1].body)).toEqual({ title: 'A title' })
    expect(fetchMock.mock.calls[0][1].headers.Authorization).toBe('Bearer test-access-token')
    vi.unstubAllGlobals()
  })

  it('refreshes once for concurrent 401 responses and retries with the new token', async () => {
    let refreshCount = 0
    const fetchMock = vi.fn(async (url, options) => {
      if (url.endsWith('/api/auth/csrf')) return Response.json({ requestToken: 'csrf-token' })
      if (url.endsWith('/api/auth/refresh')) {
        refreshCount += 1
        expect(options.headers['X-CSRF-TOKEN']).toBe('csrf-token')
        return Response.json({ accessToken: 'new-token', user: { id: 'user-1', email: 'test@example.com', role: 'User' } })
      }
      return options.headers.Authorization === 'Bearer test-access-token'
        ? new Response(null, { status: 401 }) : Response.json({ items: [], totalCount: 0 })
    })
    vi.stubGlobal('fetch', fetchMock)
    await expect(Promise.all([listConversations(), listConversations()])).resolves.toEqual([[], []])
    expect(refreshCount).toBe(1)
    expect(fetchMock.mock.calls.filter(([url, options]) => url.includes('/api/conversations') && options.headers.Authorization === 'Bearer new-token')).toHaveLength(2)
  })

  it('posts only the new message content to the conversation stream', async () => {
    const fetchMock = vi.fn(async () => new Response('event: done\ndata: {}\n\n', { headers: { 'Content-Type': 'text/event-stream' } }))
    vi.stubGlobal('fetch', fetchMock)
    for await (const _event of streamConversationMessage('c1', 'Only this prompt', new AbortController().signal)) { /* consume */ }
    expect(fetchMock.mock.calls[0][0]).toContain('/api/conversations/c1/messages/stream')
    expect(JSON.parse(fetchMock.mock.calls[0][1].body)).toEqual({ content: 'Only this prompt', mode: 'chat', documentIds: [], toolsEnabled: false })
    vi.unstubAllGlobals()
  })

  it('sends selected document IDs in document chat', async () => {
    const fetchMock = vi.fn(async () => new Response('event: done\ndata: {}\n\n'))
    vi.stubGlobal('fetch', fetchMock)
    for await (const _event of streamConversationMessage('c1', 'Use my notes', new AbortController().signal, { mode: 'rag', documentIds: ['doc-1'] })) { /* consume */ }
    expect(JSON.parse(fetchMock.mock.calls[0][1].body)).toEqual({ content: 'Use my notes', mode: 'rag', documentIds: ['doc-1'], toolsEnabled: false })
  })
})

it('sends toolsEnabled when explicitly selected', async () => {
  const fetchMock = vi.fn(async () => new Response('event: done\ndata: {}\n\n'))
  vi.stubGlobal('fetch', fetchMock)
  for await (const _event of streamConversationMessage('c1', 'Calculate 2+2', new AbortController().signal, { toolsEnabled: true })) { /* consume */ }
  expect(JSON.parse(fetchMock.mock.calls[0][1].body).toolsEnabled).toBe(true)
  vi.unstubAllGlobals()
})

describe('SSE parser', () => {
  it('parses tool activity events with safe metadata', async () => {
    await expect(collect(['event: tool_started\ndata: {"executionId":"a","toolName":"calculate"}\n\nevent: tool_finished\ndata: {"executionId":"a","toolName":"calculate","status":"completed","durationMs":2}\n\n']))
      .resolves.toEqual([{ type: 'tool_started', executionId: 'a', toolName: 'calculate', status: 'running', durationMs: 0 }, { type: 'tool_finished', executionId: 'a', toolName: 'calculate', status: 'completed', durationMs: 2 }])
  })

  it('handles split events and multiple events in one chunk', async () => {
    await expect(collect(['event: del', 'ta\ndata: {"content":"A"}\n\nevent: done\ndata: {}\n\n']))
      .resolves.toEqual([{ type: 'delta', content: 'A' }, { type: 'done' }])
  })

  it('decodes UTF-8 split between chunks with CRLF separators', async () => {
    const bytes = new TextEncoder().encode('event: delta\r\ndata: {"content":"🌱 café"}\r\n\r\nevent: done\r\ndata: {}\r\n\r\n')
    const events = []
    for await (const event of parseSseStream(byteStream(Array.from(bytes, (byte) => Uint8Array.of(byte))))) events.push(event)
    expect(events).toEqual([{ type: 'delta', content: '🌱 café' }, { type: 'done' }])
  })

  it('parses saved-message IDs before content deltas', async () => {
    await expect(collect(['event: message_saved\ndata: {"userMessageId":"u1","assistantMessageId":"a1"}\n\nevent: delta\ndata: {"content":"Hello"}\n\n']))
      .resolves.toEqual([{ type: 'message_saved', userMessageId: 'u1', assistantMessageId: 'a1' }, { type: 'delta', content: 'Hello' }])
  })

  it('parses sources events and historical citations', async () => {
    await expect(collect(['event: sources\ndata: {"sources":[{"label":"S1","documentId":"doc-1","fileName":"notes.pdf","pageNumber":4,"excerpt":"Support"}]}\n\n']))
      .resolves.toMatchObject([{ type: 'sources', sources: [{ label: 'S1', excerpt: 'Support' }] }])
    vi.stubGlobal('fetch', vi.fn(async () => Response.json({ id: 'c1', messages: [{ id: 'm1', role: 'assistant', content: 'Answer [S1]', citations: [{ sourceLabel: 'S1', documentId: null, fileName: 'notes.pdf', pageNumber: 4, excerpt: 'Saved' }] }] })))
    const details = await getConversation('c1')
    expect(details.messages[0].citations[0]).toMatchObject({ label: 'S1', documentUnavailable: true, excerpt: 'Saved' })
  })

  it('returns server error events with a fallback message', async () => {
    await expect(collect(['event: error\ndata: {}\n\n']))
      .resolves.toEqual([{ type: 'error', message: 'Unable to complete the response.' }])
  })

  it('does not treat cancellation as an API error', async () => {
    const controller = new AbortController()
    vi.stubGlobal('fetch', vi.fn(async (_url, options) => new Response(new ReadableStream({
      start(streamController) {
        streamController.enqueue(new TextEncoder().encode('event: delta\ndata: {"content":"part"}\n\n'))
        options.signal.addEventListener('abort', () => streamController.error(new DOMException('Aborted', 'AbortError')))
      },
    }))))
    const pending = (async () => { for await (const _event of streamConversationMessage('c1', 'Question', controller.signal)) controller.abort() })()
    await expect(pending).resolves.toBeUndefined()
    vi.unstubAllGlobals()
  })

  it('reports failed HTTP requests with status details', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => new Response(JSON.stringify({ detail: 'No route' }), { status: 404 })))
    await expect(listConversations()).rejects.toMatchObject({ message: 'No route', status: 404 })
    vi.unstubAllGlobals()
  })
})
