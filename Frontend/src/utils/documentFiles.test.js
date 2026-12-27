import { describe, expect, it } from 'vitest'
import { MAX_DOCUMENT_BYTES, prepareDocumentFile, validateDocumentFile } from './documentFiles'

describe('document file selection', () => {
  it('accepts valid PDF, TXT, and Markdown files', () => {
    for (const [name, type] of [['notes.pdf', 'application/pdf'], ['notes.txt', 'text/plain'], ['notes.md', 'text/markdown']]) {
      expect(validateDocumentFile(new File(['text'], name, { type }))).toBe('')
    }
  })
  it('rejects mismatched and unsupported file types', () => {
    expect(validateDocumentFile(new File(['text'], 'notes.pdf', { type: 'text/plain' }))).toContain('matching file type')
    expect(validateDocumentFile(new File(['text'], 'photo.png', { type: 'image/png' }))).toContain('PDF, TXT, or Markdown')
  })
  it('rejects empty or oversized files', () => {
    expect(validateDocumentFile(new File([], 'empty.txt', { type: 'text/plain' }))).toContain('empty')
    expect(validateDocumentFile(new File([new Uint8Array(MAX_DOCUMENT_BYTES + 1)], 'large.pdf', { type: 'application/pdf' }))).toContain('5 MB')
  })
  it('adds the backend MIME type when the browser omits it', () => {
    expect(prepareDocumentFile(new File(['# Notes'], 'notes.md')).type).toBe('text/markdown')
  })
})
