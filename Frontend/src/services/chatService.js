import { apiBaseUrl, authenticatedFetch, readApiResponse } from '@/services/apiClient'

function read(value, camel, pascal = camel[0].toUpperCase() + camel.slice(1)) {
  return value?.[camel] ?? value?.[pascal]
}

function normalizeMessage(raw, index = 0) {
  const role = String(read(raw, 'role') || '').toLowerCase()
  const status = String(read(raw, 'status') || 'completed').toLowerCase()
  return {
    id: read(raw, 'id') || `server-message-${index}`,
    role: role === 'assistant' ? 'assistant' : 'user',
    content: String(read(raw, 'content') || ''),
    status: ['streaming', 'completed', 'failed', 'cancelled'].includes(status) ? status : 'completed',
    sequenceNumber: Number(read(raw, 'sequenceNumber') ?? index),
    createdAt: read(raw, 'createdAt') || new Date().toISOString(),
    toolActivity: (read(raw, 'toolActivity') || []).map(x => ({ executionId: read(x, 'executionId'), toolName: read(x, 'toolName'), status: read(x, 'status'), durationMs: Number(read(x, 'durationMs') || 0) })),
    citations: (read(raw, 'citations') || []).map((citation) => ({
      label: String(read(citation, 'sourceLabel') || read(citation, 'label') || ''),
      documentId: read(citation, 'documentId') ? String(read(citation, 'documentId')) : null,
      chunkId: read(citation, 'chunkId') ? String(read(citation, 'chunkId')) : null,
      fileName: String(read(citation, 'fileName') || 'Unavailable document'),
      pageNumber: Number(read(citation, 'pageNumber') || 0),
      excerpt: String(read(citation, 'excerpt') || ''),
      similarity: Number(read(citation, 'similarity') || 0),
      documentUnavailable: !read(citation, 'documentId'),
    })),
  }
}

function normalizeConversation(raw) {
  return {
    id: String(read(raw, 'id') || ''),
    title: String(read(raw, 'title') || 'New conversation'),
    createdAt: read(raw, 'createdAt') || new Date().toISOString(),
    updatedAt: read(raw, 'updatedAt') || read(raw, 'createdAt') || new Date().toISOString(),
    messages: Array.isArray(read(raw, 'messages')) ? read(raw, 'messages').map(normalizeMessage) : undefined,
  }
}

async function request(path, options = {}) {
  const response = await authenticatedFetch(path, {
    ...options,
    headers: { Accept: 'application/json', ...(options.body ? { 'Content-Type': 'application/json' } : {}), ...options.headers },
  })
  return readApiResponse(response)
}

export async function checkHealth(signal) {
  const response = await fetch(`${apiBaseUrl}/health`, { signal })
  return response.ok
}

export async function listConversations(signal) {
  const allRows = []
  let page = 1
  let totalCount = Infinity
  let pageSize = 100
  while (allRows.length < totalCount) {
    const result = await request(`/api/conversations?page=${page}&pageSize=${pageSize}`, { signal })
    if (Array.isArray(result)) {
      allRows.push(...result)
      break
    }
    const rows = result?.items ?? result?.conversations ?? result?.data ?? []
    if (!Array.isArray(rows)) throw new Error('The conversation list has an unsupported response format.')
    allRows.push(...rows)
    totalCount = Number(result?.totalCount ?? allRows.length)
    pageSize = Number(result?.pageSize || pageSize)
    if (!rows.length || allRows.length >= totalCount) break
    page += 1
  }
  return allRows.map(normalizeConversation).filter((conversation) => conversation.id)
}

export async function createConversation(title = 'New conversation', signal) {
  const result = await request('/api/conversations', { method: 'POST', body: JSON.stringify({ title }), signal })
  const conversation = normalizeConversation(result?.conversation ?? result?.data ?? result)
  if (!conversation.id) throw new Error('The server did not return a conversation ID.')
  return conversation
}

export async function getConversation(id, signal) {
  const result = await request(`/api/conversations/${encodeURIComponent(id)}`, { signal })
  const conversation = normalizeConversation(result?.conversation ?? result?.data ?? result)
  if (!conversation.id) throw new Error('The server returned an invalid conversation.')
  conversation.messages = conversation.messages || []
  return conversation
}

export async function renameConversation(id, title, signal) {
  const result = await request(`/api/conversations/${encodeURIComponent(id)}`, { method: 'PATCH', body: JSON.stringify({ title }), signal })
  return result ? normalizeConversation(result.conversation ?? result.data ?? result) : { id, title }
}

export async function deleteConversation(id, signal) {
  await request(`/api/conversations/${encodeURIComponent(id)}`, { method: 'DELETE', signal })
}

function parseEvent(block) {
  let eventName = 'message'
  const data = []
  for (const line of block.split(/\r?\n/)) {
    if (!line || line.startsWith(':')) continue
    const colon = line.indexOf(':')
    const field = colon === -1 ? line : line.slice(0, colon)
    let value = colon === -1 ? '' : line.slice(colon + 1)
    if (value.startsWith(' ')) value = value.slice(1)
    if (field === 'event') eventName = value
    if (field === 'data') data.push(value)
  }
  if (!data.length) return null
  let payload
  try { payload = JSON.parse(data.join('\n')) } catch { return null }
  if (!payload || typeof payload !== 'object') return null
  if (eventName === 'delta') return typeof payload.content === 'string' ? { type: 'delta', content: payload.content } : null
  if (eventName === 'message_saved') return {
    type: 'message_saved',
    userMessageId: read(payload, 'userMessageId'),
    assistantMessageId: read(payload, 'assistantMessageId'),
  }
  if (eventName === 'sources' && Array.isArray(read(payload, 'sources'))) return {
    type: 'sources',
    sources: read(payload, 'sources').map((source) => ({
      label: String(read(source, 'label') || ''),
      documentId: read(source, 'documentId') ? String(read(source, 'documentId')) : null,
      fileName: String(read(source, 'fileName') || 'Unavailable document'),
      pageNumber: Number(read(source, 'pageNumber') || 0),
      excerpt: String(read(source, 'excerpt') || ''),
    })),
  }
  if (eventName === 'citation' && Array.isArray(read(payload, 'citations'))) return {
    type: 'sources',
    sources: read(payload, 'citations').map((source) => ({
      label: String(read(source, 'sourceLabel') || read(source, 'label') || ''),
      documentId: read(source, 'documentId') ? String(read(source, 'documentId')) : null,
      fileName: String(read(source, 'fileName') || 'Unavailable document'),
      pageNumber: Number(read(source, 'pageNumber') || 0),
      excerpt: String(read(source, 'excerpt') || ''),
    })),
  }
  if (eventName === 'tool_started' || eventName === 'tool_finished') return { type: eventName, executionId: read(payload, 'executionId'), toolName: read(payload, 'toolName'), status: read(payload, 'status') || 'running', durationMs: Number(read(payload, 'durationMs') || 0) }
  if (eventName === 'done') return { type: 'done' }
  if (eventName === 'error') return { type: 'error', message: read(payload, 'message') || 'Unable to complete the response.' }
  return null
}

export async function* parseSseStream(body) {
  const reader = body.getReader()
  const decoder = new TextDecoder()
  let buffer = ''
  try {
    while (true) {
      const { value, done } = await reader.read()
      if (done) break
      buffer += decoder.decode(value, { stream: true })
      let boundary
      while ((boundary = buffer.search(/\r?\n\r?\n/)) !== -1) {
        const block = buffer.slice(0, boundary)
        const separator = buffer.slice(boundary).match(/^\r?\n\r?\n/)?.[0] ?? '\n\n'
        buffer = buffer.slice(boundary + separator.length)
        const event = parseEvent(block)
        if (event) yield event
      }
    }
    buffer += decoder.decode()
    if (buffer.trim()) {
      const event = parseEvent(buffer)
      if (event) yield event
    }
  } finally {
    reader.releaseLock()
  }
}

export async function* streamConversationMessage(id, content, signal, options = {}) {
  const mode = options.mode === 'rag' ? 'rag' : 'chat'
  const documentIds = mode === 'rag' ? [...new Set(options.documentIds || [])] : []
  const response = await authenticatedFetch(`/api/conversations/${encodeURIComponent(id)}/messages/stream`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', Accept: 'text/event-stream' },
    body: JSON.stringify({ content, mode, documentIds, toolsEnabled: Boolean(options.toolsEnabled) }),
    signal,
  })
  if (!response.ok) {
    let detail = ''
    try { const body = await response.json(); detail = body.detail || body.message || body.title || '' } catch { /* optional body */ }
    const error = new Error(detail || `The learning service returned an error (${response.status}).`)
    error.status = response.status
    throw error
  }
  if (!response.body) throw new Error('The learning service returned an empty response.')
  let completed = false
  try {
    for await (const event of parseSseStream(response.body)) {
      if (event.type === 'done') completed = true
      yield event
      if (event.type === 'done' || event.type === 'error') return
    }
  } catch (cause) {
    if (signal.aborted || cause?.name === 'AbortError') return
    throw cause
  }
  if (!completed && !signal.aborted) throw new Error('The connection ended before the response was complete. Please try again.')
}
