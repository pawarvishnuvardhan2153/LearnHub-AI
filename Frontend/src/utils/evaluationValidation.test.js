import { describe, expect, it } from 'vitest'
import { formatMetric, validCaseDraft } from './evaluationValidation'
describe('evaluation form and dashboard', () => {
  const draft = { name: 'Golden', question: 'What is a scoped service?', expectedAnswer: 'One per scope', type: 'chat', documentIds: [] }
  it('accepts a bounded chat case and requires owned-document selection for RAG', () => {
    expect(validCaseDraft(draft)).toBe(true)
    expect(validCaseDraft({ ...draft, type: 'rag' })).toBe(false)
    expect(validCaseDraft({ ...draft, type: 'rag', documentIds: ['doc'] })).toBe(true)
  })
  it('rejects invalid lengths and too many selected documents', () => {
    expect(validCaseDraft({ ...draft, name: 'x' })).toBe(false)
    expect(validCaseDraft({ ...draft, question: 'x'.repeat(1001) })).toBe(false)
    expect(validCaseDraft({ ...draft, type: 'rag', documentIds: Array(6).fill('doc') })).toBe(false)
  })
  it('shows unavailable scores separately from actual zero and averages', () => {
    expect(formatMetric(null)).toBe('Unavailable')
    expect(formatMetric(0)).toBe('0.0')
    expect(formatMetric(3.25)).toBe('3.3')
  })
})
