import { computed, ref } from 'vue'
import { defineStore } from 'pinia'
import * as api from '@/services/authService'

let onSessionExpired = null
export function setSessionExpiredHandler(handler) { onSessionExpired = handler }
function friendlyError(cause) {
  if (cause instanceof TypeError) return 'Cannot connect to the learning service. Check that the backend is running.'
  if (cause?.status === 429) return 'Too many attempts. Please wait a moment and try again.'
  return cause?.message || 'Authentication failed. Please try again.'
}

export const useAuthStore = defineStore('auth', () => {
  const currentUser = ref(null)
  const accessToken = ref(null)
  const isInitializing = ref(true)
  const isLoading = ref(false)
  const error = ref(null)
  const isAuthenticated = computed(() => Boolean(accessToken.value && currentUser.value))
  let refreshPromise = null
  let initializePromise = null
  let initialized = false
  let sessionVersion = 0

  async function clearUserData() {
    const [{ useChatStore }, { useDocumentStore }, { useSemanticSearchStore }] = await Promise.all([
      import('@/stores/chatStore'), import('@/stores/documentStore'), import('@/stores/semanticSearchStore'),
    ])
    useChatStore().reset()
    useDocumentStore().reset()
    useSemanticSearchStore().reset()
    const { useMemoryStore } = await import('@/stores/memoryStore')
    useMemoryStore().reset()
    const { useWorkflowStore } = await import('@/stores/workflowStore')
    useWorkflowStore().reset()
    const { useApprovalStore } = await import('@/stores/approvalStore')
    const { useEvaluationStore } = await import('@/stores/evaluationStore')
    useApprovalStore().reset()
    useEvaluationStore().reset()
  }

  async function setSession(response, version = sessionVersion) {
    if (!response?.accessToken || !response?.user?.id) throw new Error('The server returned an invalid session.')
    const changedAccount = currentUser.value?.id && currentUser.value.id !== response.user.id
    if (changedAccount) await clearUserData()
    if (version !== sessionVersion) return null
    currentUser.value = response.user
    accessToken.value = response.accessToken
    error.value = null
    return response.user
  }

  async function clearSession(message = null) {
    sessionVersion += 1
    accessToken.value = null
    currentUser.value = null
    error.value = message
    await clearUserData()
  }

  async function register(email, password) {
    isLoading.value = true
    error.value = null
    try { return await api.register(email.trim(), password) }
    catch (cause) { error.value = friendlyError(cause); throw cause }
    finally { isLoading.value = false }
  }

  async function login(email, password) {
    isLoading.value = true
    error.value = null
    try {
      const response = await api.login(email.trim(), password)
      await clearUserData()
      sessionVersion += 1
      return await setSession(response)
    } catch (cause) {
      error.value = cause.status === 401 ? 'Incorrect email or password.' : friendlyError(cause)
      throw cause
    } finally { isLoading.value = false }
  }

  function refreshSession() {
    if (refreshPromise) return refreshPromise
    const version = sessionVersion
    refreshPromise = api.refresh().then((response) => {
      if (version !== sessionVersion) return null
      return setSession(response, version)
    }).catch(async (cause) => {
      const hadSession = isAuthenticated.value
      if (version === sessionVersion) {
        await clearSession(hadSession
          ? (cause.status === 401 ? 'Your session has expired. Please sign in again.' : 'Your session could not be restored. Please sign in again.')
          : null)
        if (!hadSession && cause.status !== 401) error.value = friendlyError(cause)
        if (hadSession) await onSessionExpired?.()
      }
      return null
    }).finally(() => { refreshPromise = null })
    return refreshPromise
  }

  function initializeSession() {
    if (initializePromise) return initializePromise
    if (initialized) return Promise.resolve(currentUser.value)
    if (isAuthenticated.value) { isInitializing.value = false; return Promise.resolve(currentUser.value) }
    isInitializing.value = true
    initializePromise = refreshSession().finally(() => {
      initialized = true
      isInitializing.value = false
      initializePromise = null
    })
    return initializePromise
  }

  async function logout() {
    isLoading.value = true
    const wasAuthenticated = isAuthenticated.value
    await clearSession()
    try { if (wasAuthenticated) await api.logout() }
    catch (cause) { error.value = friendlyError(cause); throw cause }
    finally { isLoading.value = false }
  }

  return { currentUser, accessToken, isAuthenticated, isInitializing, isLoading, error,
    register, login, refreshSession, logout, initializeSession, clearSession }
})
