import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { useAuthStore } from '@/stores/authStore'
import { semanticSearch } from './semanticSearchService'

beforeEach(() => {
  setActivePinia(createPinia())
  const auth = useAuthStore()
  auth.accessToken = 'test-token'
  auth.currentUser = { id: 'user-1', email: 'user@example.com', role: 'User' }
})
afterEach(() => vi.unstubAllGlobals())

describe('semantic search API', () => {
  it('sends the document filter and ranks results by similarity', async () => {
    const fetchMock = vi.fn(async () => Response.json({ results: [
      { chunkId: 'low', documentId: 'doc-1', fileName: 'notes.pdf', pageNumber: 1, content: 'Lower', similarity: 0.4 },
      { chunkId: 'high', documentId: 'doc-1', fileName: 'notes.pdf', pageNumber: 4, content: 'Higher', similarity: 0.89 },
    ] }))
    vi.stubGlobal('fetch', fetchMock)
    const results = await semanticSearch({ query: '  dependency injection  ', topK: 5, documentId: 'doc-1' })
    expect(results.map((item) => item.chunkId)).toEqual(['high', 'low'])
    expect(fetchMock.mock.calls[0][1].headers.Authorization).toBe('Bearer test-token')
    expect(JSON.parse(fetchMock.mock.calls[0][1].body)).toEqual({ query: 'dependency injection', topK: 5, documentId: 'doc-1' })
  })

  it('sends null for an all-document search and accepts empty results', async () => {
    const fetchMock = vi.fn(async () => Response.json({ results: [] }))
    vi.stubGlobal('fetch', fetchMock)
    await expect(semanticSearch({ query: 'testing', topK: 3 })).resolves.toEqual([])
    expect(JSON.parse(fetchMock.mock.calls[0][1].body).documentId).toBeNull()
  })

  it('shows backend errors', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => Response.json({ detail: 'The local embedding model is unavailable.' }, { status: 503 })))
    await expect(semanticSearch({ query: 'testing', topK: 5 })).rejects.toMatchObject({ status: 503, message: 'The local embedding model is unavailable.' })
  })
})
