import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { useAuthStore } from '@/stores/authStore'
import { deleteDocument, getDocument, getIndexStatus, indexDocument, listDocuments, uploadDocument } from './documentService'

const summary = { id: 'doc-1', fileName: 'notes.md', contentType: 'text/markdown', sizeBytes: 7, status: 'ready', pageCount: 2, createdAt: '2026-12-26T00:00:00Z' }
beforeEach(() => {
  setActivePinia(createPinia())
  const auth = useAuthStore()
  auth.accessToken = 'test-token'
  auth.currentUser = { id: 'user-1', email: 'user@example.com', role: 'User' }
})
afterEach(() => vi.unstubAllGlobals())

describe('document API adapter', () => {
  it('uploads multipart form data without setting Content-Type', async () => {
    const fetchMock = vi.fn(async () => Response.json(summary, { status: 201 }))
    vi.stubGlobal('fetch', fetchMock)
    await expect(uploadDocument(new File(['# Notes'], 'notes.md', { type: 'text/markdown' }))).resolves.toMatchObject({ id: 'doc-1' })
    const options = fetchMock.mock.calls[0][1]
    expect(options.headers.Authorization).toBe('Bearer test-token')
    expect(options.headers['Content-Type']).toBeUndefined()
    expect(options.body).toBeInstanceOf(FormData)
    expect(options.body.get('file').name).toBe('notes.md')
    expect(options.body.get('userId')).toBeNull()
  })

  it('loads summaries and sorted extracted pages', async () => {
    vi.stubGlobal('fetch', vi.fn(async (url) => Response.json(url.endsWith('/doc-1')
      ? { ...summary, pages: [{ pageNumber: 2, content: 'Second' }, { pageNumber: 1, content: 'First' }] }
      : [summary])))
    await expect(listDocuments()).resolves.toMatchObject([{ id: 'doc-1' }])
    await expect(getDocument('doc-1')).resolves.toMatchObject({ pages: [{ pageNumber: 1, content: 'First' }, { pageNumber: 2, content: 'Second' }] })
  })

  it('deletes the selected document', async () => {
    const fetchMock = vi.fn(async () => new Response(null, { status: 204 }))
    vi.stubGlobal('fetch', fetchMock)
    await deleteDocument('doc-1')
    expect(fetchMock.mock.calls[0][0]).toContain('/api/documents/doc-1')
    expect(fetchMock.mock.calls[0][1].method).toBe('DELETE')
  })

  it('gets index status and starts indexing with a bearer token', async () => {
    const fetchMock = vi.fn(async (url) => Response.json(url.endsWith('/index-status')
      ? { documentId: 'doc-1', status: 'not_indexed', chunkCount: 0, model: null, lastAttemptFailed: false }
      : { documentId: 'doc-1', status: 'indexed', chunkCount: 18 }))
    vi.stubGlobal('fetch', fetchMock)
    await expect(getIndexStatus('doc-1')).resolves.toMatchObject({ status: 'not_indexed' })
    await expect(indexDocument('doc-1')).resolves.toMatchObject({ status: 'indexed', chunkCount: 18 })
    expect(fetchMock.mock.calls[1][1]).toMatchObject({ method: 'POST' })
    expect(fetchMock.mock.calls[1][1].headers.Authorization).toBe('Bearer test-token')
  })
})
