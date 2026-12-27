import { afterEach, describe, expect, it, vi } from 'vitest'

afterEach(() => { vi.unstubAllEnvs(); vi.resetModules() })

describe('apiBaseUrl', () => {
  it('keeps localhost when VITE_API_BASE_URL is unset', async () => {
    vi.stubEnv('VITE_API_BASE_URL', undefined)
    const { apiBaseUrl } = await import('@/services/apiBaseUrl')
    expect(apiBaseUrl).toBe('http://localhost:5080')
  })
  it('uses same-origin requests for an explicit empty deployment value', async () => {
    vi.stubEnv('VITE_API_BASE_URL', '')
    const { apiBaseUrl } = await import('@/services/apiBaseUrl')
    expect(apiBaseUrl).toBe('')
  })
  it('trims a trailing slash from a configured API URL', async () => {
    vi.stubEnv('VITE_API_BASE_URL', 'http://localhost:5080/')
    const { apiBaseUrl } = await import('@/services/apiBaseUrl')
    expect(apiBaseUrl).toBe('http://localhost:5080')
  })
})
