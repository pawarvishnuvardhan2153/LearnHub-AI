import { describe, expect, it, vi } from 'vitest'
import { createMemory, getMemorySettings } from './memoryService'
vi.mock('@/services/apiClient', () => ({ authenticatedFetch: (path, options) => fetch(path, options), readApiResponse: (response) => response.json() }))

describe('memory API', () => {
  it('creates an explicit memory without user ID', async () => {
    const fetchMock = vi.fn(async () => new Response(JSON.stringify({ id: 'memory-1', content: 'I prefer C# examples', category: 'preference', isEnabled: true }), { status: 201, headers: { 'Content-Type': 'application/json' } }))
    vi.stubGlobal('fetch', fetchMock)
    const result = await createMemory('I prefer C# examples', 'preference')
    expect(result.id).toBe('memory-1')
    expect(JSON.parse(fetchMock.mock.calls[0][1].body)).toEqual({ content: 'I prefer C# examples', category: 'preference' })
    vi.unstubAllGlobals()
  })
  it('reads the global setting', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => new Response(JSON.stringify({ enabled: false }), { headers: { 'Content-Type': 'application/json' } })))
    expect(await getMemorySettings()).toEqual({ enabled: false })
    vi.unstubAllGlobals()
  })
})
