import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'

const api = vi.hoisted(() => ({ semanticSearch: vi.fn() }))
vi.mock('@/services/semanticSearchService', () => api)

describe('semantic search state', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    vi.resetAllMocks()
  })

  it('stores successful and empty searches', async () => {
    const { useSemanticSearchStore } = await import('./semanticSearchStore')
    const store = useSemanticSearchStore()
    store.query = 'dependency injection'
    store.documentId = 'doc-1'
    store.topK = 3
    api.semanticSearch.mockResolvedValueOnce([{ chunkId: 'hit-1', similarity: 0.9 }]).mockResolvedValueOnce([])
    await store.search()
    expect(api.semanticSearch).toHaveBeenCalledWith({ query: 'dependency injection', topK: 3, documentId: 'doc-1' }, expect.any(AbortSignal))
    expect(store.results).toHaveLength(1)
    await store.search()
    expect(store.results).toEqual([])
    expect(store.hasSearched).toBe(true)
  })

  it('reports invalid queries and API failures', async () => {
    const { useSemanticSearchStore } = await import('./semanticSearchStore')
    const store = useSemanticSearchStore()
    await store.search()
    expect(store.error).toContain('Enter a search query')
    expect(api.semanticSearch).not.toHaveBeenCalled()
    store.query = 'testing'
    api.semanticSearch.mockRejectedValue(new Error('Model unavailable'))
    await store.search()
    expect(store.error).toBe('Model unavailable')
    expect(store.loading).toBe(false)
  })

  it('cancels an old request and ignores its late response', async () => {
    const { useSemanticSearchStore } = await import('./semanticSearchStore')
    const store = useSemanticSearchStore()
    let finishOld
    api.semanticSearch.mockImplementationOnce(() => new Promise((resolve) => { finishOld = resolve }))
      .mockResolvedValueOnce([{ chunkId: 'new' }])
    store.query = 'old query'
    const old = store.search()
    const oldSignal = api.semanticSearch.mock.calls[0][1]
    store.query = 'new query'
    await store.search()
    finishOld([{ chunkId: 'old' }])
    await old
    expect(oldSignal.aborted).toBe(true)
    expect(store.results.map((item) => item.chunkId)).toEqual(['new'])
  })
})
