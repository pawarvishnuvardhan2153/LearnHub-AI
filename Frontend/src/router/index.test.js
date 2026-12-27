import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'

vi.mock('@/services/authService', () => ({
  refresh: vi.fn(async () => { throw Object.assign(new Error('No session'), { status: 401 }) }),
}))

describe('protected routes', () => {
  beforeEach(() => setActivePinia(createPinia()))

  it('waits for restoration, redirects guests, and allows a signed-in user', async () => {
    const { default: router } = await import('./index')
    const { useAuthStore } = await import('@/stores/authStore')
    await router.push('/chat/saved-id')
    expect(router.currentRoute.value.name).toBe('login')
    expect(router.currentRoute.value.query.redirect).toBe('/chat/saved-id')
    await router.push('/documents/doc-1')
    expect(router.currentRoute.value.name).toBe('login')
    expect(router.currentRoute.value.query.redirect).toBe('/documents/doc-1')
    await router.push('/semantic-search')
    expect(router.currentRoute.value.name).toBe('login')
    expect(router.currentRoute.value.query.redirect).toBe('/semantic-search')
    const auth = useAuthStore()
    auth.accessToken = 'access-token'
    auth.currentUser = { id: 'user-1', email: 'user@example.com', role: 'User' }
    await router.push('/profile')
    expect(router.currentRoute.value.name).toBe('profile')
    await router.push('/documents')
    expect(router.currentRoute.value.name).toBe('documents')
    await router.push('/semantic-search')
    expect(router.currentRoute.value.name).toBe('semantic-search')
  })
})
