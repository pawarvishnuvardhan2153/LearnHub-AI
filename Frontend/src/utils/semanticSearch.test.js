import { describe, expect, it } from 'vitest'
import { validateSearch } from './semanticSearch'

describe('semantic search validation', () => {
  it('requires a useful query', () => {
    expect(validateSearch('   ', 5)).toContain('Enter a search query')
    expect(validateSearch('a'.repeat(1001), 5)).toContain('1000')
    expect(validateSearch('dependency injection', 5)).toBe('')
  })
  it('enforces backend topK limits', () => {
    expect(validateSearch('testing', 0)).toContain('between 1 and 20')
    expect(validateSearch('testing', 21)).toContain('between 1 and 20')
    expect(validateSearch('testing', 2.5)).toContain('between 1 and 20')
  })
})
