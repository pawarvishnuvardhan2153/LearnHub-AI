import { apiBaseUrl } from '@/services/apiBaseUrl'
let csrfToken = null
let csrfRequest = null

export function clearCsrfToken() { csrfToken = null }

async function csrf() {
  if (csrfToken) return csrfToken
  if (!csrfRequest) {
    csrfRequest = fetch(`${apiBaseUrl}/api/auth/csrf`, { credentials: 'include' })
      .then(async (response) => {
        if (!response.ok) throw new Error('Unable to start a secure session. Please try again.')
        const body = await response.json()
        if (!body.requestToken) throw new Error('The server did not provide a CSRF token.')
        csrfToken = body.requestToken
        return csrfToken
      }).finally(() => { csrfRequest = null })
  }
  return csrfRequest
}

async function authRequest(path, { method = 'POST', body, token, csrfRequired = false } = {}) {
  const headers = { Accept: 'application/json' }
  if (body) headers['Content-Type'] = 'application/json'
  if (token) headers.Authorization = `Bearer ${token}`
  if (csrfRequired) headers['X-CSRF-TOKEN'] = await csrf()
  const response = await fetch(`${apiBaseUrl}/api/auth/${path}`, {
    method, credentials: 'include', headers, ...(body ? { body: JSON.stringify(body) } : {}),
  })
  if (!response.ok) {
    let problem = {}
    try { problem = await response.json() } catch { /* empty or non-JSON error */ }
    const validation = problem.errors && typeof problem.errors === 'object'
      ? Object.values(problem.errors).flat().join(' ') : ''
    const message = validation || problem.detail || problem.title || `Authentication failed (${response.status}).`
    const error = new Error(message)
    error.status = response.status
    throw error
  }
  return response.status === 204 ? null : response.json()
}

export const register = (email, password) => authRequest('register', { body: { email, password } })
export const login = (email, password) => authRequest('login', { body: { email, password }, csrfRequired: true })
export const refresh = () => authRequest('refresh', { csrfRequired: true })
export const logout = () => authRequest('logout', { csrfRequired: true })
export const me = (token) => authRequest('me', { method: 'GET', token })
