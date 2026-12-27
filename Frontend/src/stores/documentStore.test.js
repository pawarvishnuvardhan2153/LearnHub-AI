import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'

const api = vi.hoisted(() => ({ listDocuments: vi.fn(), getDocument: vi.fn(), uploadDocument: vi.fn(), deleteDocument: vi.fn(), getIndexStatus: vi.fn(), indexDocument: vi.fn() }))
vi.mock('@/services/documentService', () => api)
const summary = (id) => ({ id, fileName: `${id}.txt`, contentType: 'text/plain', sizeBytes: 12, pageCount: 1, status: 'ready', createdAt: '2026-12-26T00:00:00Z' })

describe('document library state', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    vi.resetAllMocks()
    api.listDocuments.mockResolvedValue([])
    api.deleteDocument.mockResolvedValue(undefined)
    api.getIndexStatus.mockResolvedValue({ documentId: 'one', status: 'not_indexed', chunkCount: 0, model: null, lastAttemptFailed: false })
  })

  it('loads the current user document list', async () => {
    const { useDocumentStore } = await import('./documentStore')
    api.listDocuments.mockResolvedValue([summary('one')])
    const library = useDocumentStore()
    await library.loadDocuments()
    expect(library.documents.map((item) => item.id)).toEqual(['one'])
    expect(library.loading).toBe(false)
  })

  it('adds an uploaded document and refreshes the list', async () => {
    const { useDocumentStore } = await import('./documentStore')
    api.uploadDocument.mockResolvedValue(summary('new'))
    api.listDocuments.mockResolvedValue([summary('new')])
    const library = useDocumentStore()
    await library.uploadDocument(new File(['text'], 'new.txt', { type: 'text/plain' }))
    expect(library.documents[0].id).toBe('new')
    expect(library.success).toContain('ready')
    expect(api.listDocuments).toHaveBeenCalledTimes(1)
  })

  it('reports upload failure without adding a document', async () => {
    const { useDocumentStore } = await import('./documentStore')
    api.uploadDocument.mockRejectedValue(new Error('The PDF has too many pages.'))
    const library = useDocumentStore()
    await library.uploadDocument(new File(['bad'], 'bad.pdf', { type: 'application/pdf' }))
    expect(library.error).toContain('too many pages')
    expect(library.documents).toEqual([])
    expect(library.uploading).toBe(false)
  })

  it('opens document details and deletes after confirmation action', async () => {
    const { useDocumentStore } = await import('./documentStore')
    api.getDocument.mockResolvedValue({ ...summary('one'), pages: [{ pageNumber: 1, content: 'Text' }] })
    const library = useDocumentStore()
    library.documents = [summary('one')]
    await library.openDocument('one')
    expect(library.currentDocument.pages[0].content).toBe('Text')
    await library.deleteDocument('one')
    expect(api.deleteDocument).toHaveBeenCalledWith('one', expect.any(AbortSignal))
    expect(library.currentDocument).toBeNull()
    expect(library.documents).toEqual([])
  })

  it('ignores an old list response after account data is cleared', async () => {
    const { useDocumentStore } = await import('./documentStore')
    let finish
    api.listDocuments.mockImplementation(() => new Promise((resolve) => { finish = resolve }))
    const library = useDocumentStore()
    const pending = library.loadDocuments()
    library.reset()
    finish([summary('old-account')])
    await pending
    expect(library.documents).toEqual([])
  })

  it('loads status and indexes once when clicked twice', async () => {
    const { useDocumentStore } = await import('./documentStore')
    const library = useDocumentStore()
    await library.loadIndexStatus('one')
    expect(library.indexStatuses.one.status).toBe('not_indexed')
    let finish
    api.indexDocument.mockImplementation(() => new Promise((resolve) => { finish = resolve }))
    const pending = library.indexDocument('one')
    await library.indexDocument('one')
    expect(api.indexDocument).toHaveBeenCalledTimes(1)
    finish({ documentId: 'one', status: 'indexed', chunkCount: 18 })
    await pending
    expect(library.indexStatuses.one).toMatchObject({ status: 'indexed', chunkCount: 18 })
    expect(library.indexingIds).toEqual([])
  })

  it('shows indexing errors and allows a safe retry', async () => {
    const { useDocumentStore } = await import('./documentStore')
    const library = useDocumentStore()
    library.indexStatuses.one = { documentId: 'one', status: 'indexed', chunkCount: 8, model: 'old-model' }
    api.indexDocument.mockRejectedValueOnce(new Error('The local embedding model is unavailable.'))
      .mockResolvedValueOnce({ documentId: 'one', status: 'indexed', chunkCount: 18 })
    api.getIndexStatus.mockResolvedValue({ documentId: 'one', status: 'indexed', chunkCount: 8, model: 'old-model', lastAttemptFailed: true })
    await library.indexDocument('one')
    expect(library.indexErrors.one).toContain('unavailable')
    expect(library.indexStatuses.one.chunkCount).toBe(8)
    await library.indexDocument('one')
    expect(library.indexStatuses.one).toMatchObject({ status: 'indexed', chunkCount: 18, lastAttemptFailed: false })
  })
})
