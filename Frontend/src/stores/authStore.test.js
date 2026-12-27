import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'

const api = vi.hoisted(() => ({
  register: vi.fn(), login: vi.fn(), refresh: vi.fn(), logout: vi.fn(),
}))
vi.mock('@/services/authService', () => api)
const chatApi = vi.hoisted(() => ({ streamConversationMessage: vi.fn() }))
vi.mock('@/services/chatService', () => ({
  ...chatApi,
  createConversation: vi.fn(), deleteConversation: vi.fn(), getConversation: vi.fn(),
  listConversations: vi.fn(), renameConversation: vi.fn(),
}))

const session = (id = 'user-1', token = 'access-1') => ({
  accessToken: token, expiresIn: 900, user: { id, email: `${id}@example.com`, role: 'User' },
})

describe('authentication state', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    vi.resetAllMocks()
    api.refresh.mockRejectedValue(Object.assign(new Error('Invalid refresh session'), { status: 401 }))
    api.logout.mockResolvedValue(null)
  })

  it('logs in and keeps the access token in memory', async () => {
    const { useAuthStore } = await import('./authStore')
    api.login.mockResolvedValue(session())
    const auth = useAuthStore()
    await auth.login(' user-1@example.com ', 'password')
    expect(api.login).toHaveBeenCalledWith('user-1@example.com', 'password')
    expect(auth.isAuthenticated).toBe(true)
    expect(auth.accessToken).toBe('access-1')
  })

  it('shows a friendly login error without authenticating', async () => {
    const { useAuthStore } = await import('./authStore')
    api.login.mockRejectedValue(Object.assign(new Error('Invalid credentials'), { status: 401 }))
    const auth = useAuthStore()
    await expect(auth.login('a@example.com', 'wrong')).rejects.toThrow()
    expect(auth.error).toBe('Incorrect email or password.')
    expect(auth.isAuthenticated).toBe(false)
  })

  it('passes backend password validation errors through registration', async () => {
    const { useAuthStore } = await import('./authStore')
    api.register.mockRejectedValue(new Error('Passwords must have a non alphanumeric character.'))
    const auth = useAuthStore()
    await expect(auth.register('a@example.com', 'Password12345')).rejects.toThrow()
    expect(auth.error).toContain('non alphanumeric')
  })

  it('restores once and shares concurrent refresh calls', async () => {
    const { useAuthStore } = await import('./authStore')
    api.refresh.mockResolvedValue(session())
    const auth = useAuthStore()
    await Promise.all([auth.initializeSession(), auth.initializeSession(), auth.refreshSession()])
    expect(api.refresh).toHaveBeenCalledTimes(1)
    expect(auth.isInitializing).toBe(false)
    expect(auth.isAuthenticated).toBe(true)
  })

  it('clears an expired session and its chat history', async () => {
    const { useAuthStore } = await import('./authStore')
    const { useChatStore } = await import('./chatStore')
    api.login.mockResolvedValue(session())
    const auth = useAuthStore()
    const chat = useChatStore()
    await auth.login('user-1@example.com', 'password')
    chat.conversations = [{ id: 'secret', title: 'Private chat' }]
    await auth.refreshSession()
    expect(auth.isAuthenticated).toBe(false)
    expect(auth.error).toContain('expired')
    expect(chat.conversations).toEqual([])
  })

  it('clears chat and token on logout', async () => {
    const { useAuthStore } = await import('./authStore')
    const { useChatStore } = await import('./chatStore')
    const { useDocumentStore } = await import('./documentStore')
    const { useSemanticSearchStore } = await import('./semanticSearchStore')
    const { useApprovalStore } = await import('./approvalStore')
    const { useEvaluationStore } = await import('./evaluationStore')
    const { useWorkflowStore } = await import('./workflowStore')
    api.login.mockResolvedValue(session())
    const auth = useAuthStore()
    const chat = useChatStore()
    const documents = useDocumentStore()
    const search = useSemanticSearchStore()
    const approvals = useApprovalStore()
    const evaluations = useEvaluationStore()
    const workflows = useWorkflowStore()
    await auth.login('user-1@example.com', 'password')
    chat.conversations = [{ id: 'secret', title: 'Private chat' }]
    documents.documents = [{ id: 'private-document', fileName: 'notes.txt' }]
    search.results = [{ chunkId: 'private-chunk', content: 'Private text' }]
    approvals.approvals = [{ id: 'private-approval' }]
    evaluations.cases = [{ id: 'private-case' }]
    workflows.history = [{ id: 'private-workflow' }]
    await auth.logout()
    expect(api.logout).toHaveBeenCalledTimes(1)
    expect(auth.accessToken).toBeNull()
    expect(chat.conversations).toEqual([])
    expect(documents.documents).toEqual([])
    expect(search.results).toEqual([])
    expect(approvals.approvals).toEqual([])
    expect(evaluations.cases).toEqual([])
    expect(workflows.history).toEqual([])
  })

  it('clears document data before switching accounts', async () => {
    const { useAuthStore } = await import('./authStore')
    const { useDocumentStore } = await import('./documentStore')
    api.login.mockResolvedValue(session('user-1'))
    api.refresh.mockResolvedValue(session('user-2', 'access-2'))
    const auth = useAuthStore()
    const documents = useDocumentStore()
    await auth.login('user-1@example.com', 'password')
    documents.documents = [{ id: 'private-document', fileName: 'notes.txt' }]
    await auth.refreshSession()
    expect(auth.currentUser.id).toBe('user-2')
    expect(documents.documents).toEqual([])
  })

  it('aborts an active chat stream on logout', async () => {
    const { useAuthStore } = await import('./authStore')
    const { useChatStore } = await import('./chatStore')
    api.login.mockResolvedValue(session())
    const auth = useAuthStore()
    const chat = useChatStore()
    await auth.login('user-1@example.com', 'password')
    chat.conversations = [{ id: 'chat-1', title: 'Chat', messages: [], createdAt: '2026-01-01', updatedAt: '2026-01-01' }]
    chat.activeConversationId = 'chat-1'
    let started
    const streamStarted = new Promise((resolve) => { started = resolve })
    let observedSignal
    chatApi.streamConversationMessage.mockImplementation(async function* (_id, _content, signal) {
      observedSignal = signal
      started()
      await new Promise((resolve) => signal.addEventListener('abort', resolve, { once: true }))
    })
    const pending = chat.sendMessage('Question')
    await streamStarted
    await auth.logout()
    await pending
    expect(observedSignal.aborted).toBe(true)
    expect(chat.conversations).toEqual([])
  })
})
