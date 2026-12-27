import { authenticatedFetch, readApiResponse } from '@/services/apiClient'
import { prepareDocumentFile } from '@/utils/documentFiles'

function normalizeDocument(raw) {
  if (!raw?.id) throw new Error('The server returned an invalid document.')
  return {
    id: String(raw.id),
    fileName: String(raw.fileName || ''),
    contentType: String(raw.contentType || ''),
    sizeBytes: Number(raw.sizeBytes || 0),
    status: String(raw.status || ''),
    pageCount: Number(raw.pageCount || 0),
    createdAt: raw.createdAt,
    ...(Array.isArray(raw.pages) ? { pages: raw.pages.map((page) => ({
      pageNumber: Number(page.pageNumber), content: String(page.content || ''),
    })).sort((a, b) => a.pageNumber - b.pageNumber) } : {}),
  }
}

export async function listDocuments(signal) {
  const result = await readApiResponse(await authenticatedFetch('/api/documents', { signal, headers: { Accept: 'application/json' } }))
  if (!Array.isArray(result)) throw new Error('The server returned an invalid document list.')
  return result.map(normalizeDocument)
}

export async function getDocument(id, signal) {
  const result = await readApiResponse(await authenticatedFetch(`/api/documents/${encodeURIComponent(id)}`, { signal, headers: { Accept: 'application/json' } }))
  const document = normalizeDocument(result)
  document.pages ||= []
  return document
}

export async function uploadDocument(file, signal) {
  const form = new FormData()
  form.append('file', prepareDocumentFile(file))
  const result = await readApiResponse(await authenticatedFetch('/api/documents', {
    method: 'POST', body: form, signal, headers: { Accept: 'application/json' },
  }))
  return normalizeDocument(result)
}

export async function deleteDocument(id, signal) {
  await readApiResponse(await authenticatedFetch(`/api/documents/${encodeURIComponent(id)}`, {
    method: 'DELETE', signal, headers: { Accept: 'application/json' },
  }))
}

export async function getIndexStatus(id, signal) {
  const result = await readApiResponse(await authenticatedFetch(`/api/documents/${encodeURIComponent(id)}/index-status`, {
    signal, headers: { Accept: 'application/json' },
  }))
  if (!result?.documentId || !result?.status) throw new Error('The server returned an invalid index status.')
  return {
    documentId: String(result.documentId), status: String(result.status).toLowerCase(),
    chunkCount: Number(result.chunkCount || 0), model: result.model || null,
    lastAttemptFailed: Boolean(result.lastAttemptFailed),
  }
}

export async function indexDocument(id, signal) {
  const result = await readApiResponse(await authenticatedFetch(`/api/documents/${encodeURIComponent(id)}/index`, {
    method: 'POST', signal, headers: { Accept: 'application/json' },
  }))
  if (!result?.documentId || result.status !== 'indexed') throw new Error('The server returned an invalid indexing result.')
  return { documentId: String(result.documentId), status: 'indexed', chunkCount: Number(result.chunkCount || 0) }
}
