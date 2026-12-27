import { computed, ref } from 'vue'
import { defineStore } from 'pinia'
import {
  createConversation as createConversationRequest,
  deleteConversation as deleteConversationRequest,
  getConversation,
  listConversations,
  renameConversation as renameConversationRequest,
  streamConversationMessage,
} from '@/services/chatService'
import { useDocumentStore } from '@/stores/documentStore'

const now = () => new Date().toISOString()
const temporaryId = () => `temp-${crypto.randomUUID()}`
const newestFirst = (items) => [...items].sort((a, b) => Date.parse(b.updatedAt) - Date.parse(a.updatedAt))

export const useChatStore = defineStore('chat', () => {
  const conversations = ref([])
  const activeConversationId = ref(null)
  const loadingConversations = ref(false)
  const loadingMessageForId = ref(null)
  const error = ref(null)
  const chatMode = ref('chat')
  const toolsEnabled = ref(false)
  const selectedDocumentIds = ref([])
  const retrievalLoading = ref(false)
  const highlightedSourceLabel = ref(null)
  const controllers = new Map()
  const streamCompletions = new Map()
  const detailLoads = new Map()
  const documentStore = useDocumentStore()
  let sessionEpoch = 0
  const currentConversation = computed(() => conversations.value.find((item) => item.id === activeConversationId.value) ?? null)
  const currentMessages = computed(() => currentConversation.value?.messages ?? [])
  const loadingMessages = computed(() => loadingMessageForId.value === activeConversationId.value && Boolean(activeConversationId.value))
  const isGenerating = computed(() => currentMessages.value.some((message) => message.status === 'streaming'))

  const availableIndexedDocuments = computed(() => documentStore.documents.filter((document) =>
    documentStore.indexStatuses[document.id]?.status === 'indexed'))

  async function refreshIndexedDocuments() {
    const epoch = sessionEpoch
    const loaded = await documentStore.loadDocuments()
    if (epoch !== sessionEpoch) return []
    if (!loaded && documentStore.error) {
      error.value = documentStore.error
      return []
    }
    const summaries = [...documentStore.documents]
    await Promise.all(summaries.map((document) => documentStore.loadIndexStatus(document.id)))
    if (epoch !== sessionEpoch) return []
    const available = availableIndexedDocuments.value
    selectedDocumentIds.value = selectedDocumentIds.value.filter((id) => available.some((document) => document.id === id))
    return available
  }

  function reset() {
    sessionEpoch += 1
    for (const controller of controllers.values()) controller.abort()
    controllers.clear()
    streamCompletions.clear()
    detailLoads.clear()
    conversations.value = []
    activeConversationId.value = null
    loadingConversations.value = false
    loadingMessageForId.value = null
    error.value = null
    chatMode.value = 'chat'
    toolsEnabled.value = false
    selectedDocumentIds.value = []
    retrievalLoading.value = false
    highlightedSourceLabel.value = null
  }

  async function loadConversations() {
    const epoch = sessionEpoch
    loadingConversations.value = true
    error.value = null
    try {
      const summaries = await listConversations()
      if (epoch !== sessionEpoch) return []
      conversations.value = newestFirst(summaries.map((summary) => {
        const existing = conversations.value.find((item) => item.id === summary.id)
        return { ...summary, messages: existing?.messages ?? summary.messages }
      }))
      if (activeConversationId.value && !conversations.value.some((item) => item.id === activeConversationId.value)) {
        activeConversationId.value = null
      }
      return conversations.value
    } catch (cause) {
      if (epoch !== sessionEpoch) return []
      error.value = cause instanceof Error ? cause.message : 'Unable to load conversations.'
      return []
    } finally {
      if (epoch === sessionEpoch) loadingConversations.value = false
    }
  }

  async function createConversation(title = 'New conversation') {
    const epoch = sessionEpoch
    error.value = null
    try {
      const created = await createConversationRequest(title)
      if (epoch !== sessionEpoch) return null
      const conversation = { ...created, messages: [] }
      conversations.value = newestFirst([conversation, ...conversations.value.filter((item) => item.id !== conversation.id)])
      activeConversationId.value = conversation.id
      return conversations.value.find((item) => item.id === conversation.id)
    } catch (cause) {
      if (epoch !== sessionEpoch) return null
      error.value = cause instanceof Error ? cause.message : 'Unable to create a conversation.'
      throw cause
    }
  }

  async function openConversation(id, { force = false, activate = true } = {}) {
    const epoch = sessionEpoch
    if (activate) activeConversationId.value = id
    error.value = null
    const existing = conversations.value.find((item) => item.id === id)
    if (!force && existing?.messages) return existing
    if (detailLoads.has(id)) return detailLoads.get(id)

    loadingMessageForId.value = id
    const task = getConversation(id).then((details) => {
      if (epoch !== sessionEpoch) return null
      const index = conversations.value.findIndex((item) => item.id === id)
      const previous = index >= 0 ? conversations.value[index] : null
      const messages = details.messages || []
      const cancelled = previous?.messages?.filter((message) => message.status === 'cancelled' && message.content) ?? []
      const messageIds = new Set(messages.map((message) => message.id))
      const merged = messages.map((message) => {
        const localCancelled = cancelled.find((item) => item.id === message.id)
        if (localCancelled && (!message.content || message.status === 'streaming')) {
          return { ...message, content: localCancelled.content, status: 'cancelled' }
        }
        return message
      })
      merged.push(...cancelled.filter((message) => !messageIds.has(message.id)))
      merged.sort((a, b) => a.sequenceNumber - b.sequenceNumber)
      const updated = { ...details, messages: merged }
      if (index >= 0) conversations.value.splice(index, 1, updated)
      else conversations.value.unshift(updated)
      conversations.value = newestFirst(conversations.value)
      return updated
    }).catch((cause) => {
      if (epoch !== sessionEpoch) return null
      if (activeConversationId.value === id) error.value = cause instanceof Error ? cause.message : 'Unable to open this conversation.'
      if (cause?.status === 404 && activeConversationId.value === id) activeConversationId.value = null
      throw cause
    }).finally(() => {
      if (epoch === sessionEpoch) {
        detailLoads.delete(id)
        if (loadingMessageForId.value === id) loadingMessageForId.value = null
      }
    })
    detailLoads.set(id, task)
    try { return await task } catch { return null }
  }

  async function renameConversation(id, rawTitle) {
    const epoch = sessionEpoch
    const title = rawTitle.trim()
    if (!title) throw new Error('Conversation title cannot be empty.')
    error.value = null
    try {
      const updated = await renameConversationRequest(id, title)
      if (epoch !== sessionEpoch) return null
      conversations.value = newestFirst(conversations.value.map((item) => item.id === id ? { ...item, ...updated, title: updated.title || title, updatedAt: updated.updatedAt || now() } : item))
      return conversations.value.find((item) => item.id === id)
    } catch (cause) {
      if (epoch !== sessionEpoch) return null
      error.value = cause instanceof Error ? cause.message : 'Unable to rename this conversation.'
      throw cause
    }
  }

  async function deleteConversation(id) {
    const epoch = sessionEpoch
    error.value = null
    controllers.get(id)?.abort()
    try {
      await streamCompletions.get(id)
      await deleteConversationRequest(id)
      if (epoch !== sessionEpoch) return
      conversations.value = conversations.value.filter((item) => item.id !== id)
      if (activeConversationId.value === id) activeConversationId.value = null
    } catch (cause) {
      if (epoch !== sessionEpoch) return
      error.value = cause instanceof Error ? cause.message : 'Unable to delete this conversation.'
      throw cause
    }
  }

  function reconcileCancelled(id) {
    const epoch = sessionEpoch
    window.setTimeout(() => {
      if (epoch === sessionEpoch && conversations.value.some((item) => item.id === id)) openConversation(id, { force: true, activate: false })
    }, 450)
  }

  function stopGeneration(id = activeConversationId.value) {
    if (!id) return
    controllers.get(id)?.abort()
  }

  async function sendMessage(rawContent) {
    const epoch = sessionEpoch
    const content = String(rawContent || '').trim()
    if (!content) return
    if (chatMode.value === 'rag' && !selectedDocumentIds.value.length) {
      error.value = 'Select at least one indexed document before sending.'
      return
    }
    if (chatMode.value === 'rag' && selectedDocumentIds.value.some((id) => !availableIndexedDocuments.value.some((document) => document.id === id))) {
      error.value = 'A selected document is no longer indexed. Refresh your document selection.'
      return
    }
    let conversation = currentConversation.value
    if (!conversation) {
      try { conversation = await createConversation() } catch (cause) {
        error.value = cause instanceof Error ? cause.message : 'Unable to create a conversation.'
        return
      }
    }
    if (!conversation || epoch !== sessionEpoch) return
    if (!Array.isArray(conversation.messages)) {
      const loaded = await openConversation(conversation.id)
      if (!loaded) return
      conversation = conversations.value.find((item) => item.id === conversation.id)
    }
    if (!conversation) return
    if (epoch !== sessionEpoch) return
    const conversationId = conversation.id
    if (controllers.has(conversationId)) return
    const mode = chatMode.value === 'rag' ? 'rag' : 'chat'
    const documentIds = mode === 'rag' ? [...selectedDocumentIds.value] : []
    error.value = null

    const userMessage = { id: temporaryId(), role: 'user', content, status: 'completed', sequenceNumber: conversation.messages.length + 1, createdAt: now() }
    const assistantMessage = { id: temporaryId(), role: 'assistant', content: '', citations: [], toolActivity: [], status: 'streaming', sequenceNumber: conversation.messages.length + 2, createdAt: now() }
    conversation.messages.push(userMessage, assistantMessage)
    const savedUser = conversation.messages.at(-2)
    const streamedAnswer = conversation.messages.at(-1)
    if (conversation.title === 'New conversation') {
      conversation.title = content.replace(/\s+/g, ' ').trim().slice(0, 60) || 'New conversation'
    }
    conversation.updatedAt = now()
    const controller = new AbortController()
    if (mode === 'rag') retrievalLoading.value = true
    controllers.set(conversationId, controller)
    let finishStream
    const streamCompletion = new Promise((resolve) => { finishStream = resolve })
    streamCompletions.set(conversationId, streamCompletion)

    try {
      for await (const event of streamConversationMessage(conversationId, content, controller.signal, { mode, documentIds, toolsEnabled: toolsEnabled.value })) {
        if (epoch !== sessionEpoch) return
        if (event.type === 'message_saved') {
          if (event.userMessageId) savedUser.id = event.userMessageId
          if (event.assistantMessageId) streamedAnswer.id = event.assistantMessageId
        } else if (event.type === 'delta') {
          streamedAnswer.content += event.content
        } else if (event.type === 'tool_started') {
          streamedAnswer.toolActivity.push({ executionId: event.executionId, toolName: event.toolName, status: 'running', durationMs: 0 })
        } else if (event.type === 'tool_finished') {
          const item = streamedAnswer.toolActivity.find(x => x.executionId === event.executionId)
          if (item) { item.status = event.status; item.durationMs = event.durationMs }
        } else if (event.type === 'sources') {
          streamedAnswer.citations = event.sources.map((source) => ({ ...source, similarity: Number(source.similarity || 0), documentUnavailable: !source.documentId }))
          if (epoch === sessionEpoch) retrievalLoading.value = false
        } else if (event.type === 'error') {
          throw new Error(event.message)
        }
      }
      if (controller.signal.aborted) {
        streamedAnswer.status = 'cancelled'
        reconcileCancelled(conversationId)
      } else {
        streamedAnswer.status = 'completed'
      }
    } catch (cause) {
      if (epoch !== sessionEpoch) return
      if (controller.signal.aborted || cause?.name === 'AbortError') {
        streamedAnswer.status = 'cancelled'
        reconcileCancelled(conversationId)
      } else {
        streamedAnswer.status = 'failed'
        error.value = cause instanceof Error ? cause.message : 'Something went wrong. Please try again.'
      }
    } finally {
      if (epoch === sessionEpoch) retrievalLoading.value = false
      finishStream()
      if (epoch === sessionEpoch) {
        if (controllers.get(conversationId) === controller) controllers.delete(conversationId)
        if (streamCompletions.get(conversationId) === streamCompletion) streamCompletions.delete(conversationId)
        conversation.updatedAt = now()
        conversations.value = newestFirst(conversations.value)
      }
    }
  }

  return {
    conversations,
    activeConversationId,
    currentConversation,
    currentMessages,
    loadingConversations,
    loadingMessages,
    isGenerating,
    error,
    createConversation,
    loadConversations,
    openConversation,
    renameConversation,
    deleteConversation,
    sendMessage,
    stopGeneration,
    chatMode,
    toolsEnabled,
    selectedDocumentIds,
    retrievalLoading,
    highlightedSourceLabel,
    highlightSource(label) { highlightedSourceLabel.value = label },
    availableIndexedDocuments,
    setChatMode(mode) {
      chatMode.value = mode === 'rag' ? 'rag' : 'chat'
      if (chatMode.value === 'rag' && !selectedDocumentIds.value.length) refreshIndexedDocuments()
    },
    toggleDocument(id) {
      selectedDocumentIds.value = selectedDocumentIds.value.includes(id)
        ? selectedDocumentIds.value.filter((item) => item !== id) : [...selectedDocumentIds.value, id]
    },
    removeDocument(id) { selectedDocumentIds.value = selectedDocumentIds.value.filter((item) => item !== id) },
    refreshIndexedDocuments,
    reset,
  }
})
