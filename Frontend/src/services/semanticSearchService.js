import { authenticatedFetch, readApiResponse } from '@/services/apiClient'
import { validateSearch } from '@/utils/semanticSearch'

export async function semanticSearch({ query, topK = 5, documentId = null }, signal) {
  const validation = validateSearch(query, topK)
  if (validation) throw new Error(validation)
  const body = { query: query.trim(), topK: Number(topK), documentId: documentId || null }
  const response = await authenticatedFetch('/api/search/semantic', {
    method: 'POST', signal, headers: { Accept: 'application/json', 'Content-Type': 'application/json' },
    body: JSON.stringify(body),
  })
  const result = await readApiResponse(response)
  if (!Array.isArray(result?.results)) throw new Error('The server returned an invalid search result.')
  return result.results.map((item) => ({
    chunkId: String(item.chunkId), documentId: String(item.documentId),
    fileName: String(item.fileName || ''), pageNumber: Number(item.pageNumber),
    content: String(item.content || ''), similarity: Number(item.similarity),
  })).sort((a, b) => b.similarity - a.similarity)
}
