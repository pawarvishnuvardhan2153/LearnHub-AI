import { useAuthStore } from '@/stores/authStore'
import { apiBaseUrl } from '@/services/apiBaseUrl'

export { apiBaseUrl } from '@/services/apiBaseUrl'

export async function authenticatedFetch(path, options = {}) {
  const auth = useAuthStore()
  if (!auth.accessToken) {
    const error = new Error('Please sign in to continue.')
    error.status = 401
    throw error
  }
  const send = (token) => fetch(`${apiBaseUrl}${path}`, {
    ...options,
    headers: { ...options.headers, Authorization: `Bearer ${token}` },
  })
  const originalToken = auth.accessToken
  let response = await send(originalToken)
  if (response.status === 401 && !options.signal?.aborted) {
    const user = auth.accessToken !== originalToken ? auth.currentUser : await auth.refreshSession()
    if (user && auth.accessToken && !options.signal?.aborted) response = await send(auth.accessToken)
  }
  return response
}

export async function readApiResponse(response) {
  if (!response.ok) {
    let detail = ''
    try {
      const body = await response.json()
      detail = body.detail || body.message || body.title || ''
    } catch { /* response may be plain text or empty */ }
    const error = new Error(detail || `The learning service returned an error (${response.status}).`)
    error.status = response.status
    throw error
  }
  if (response.status === 204) return null
  const text = await response.text()
  return text ? JSON.parse(text) : null
}
