import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
const api = vi.hoisted(() => ({ listApprovals: vi.fn(), getApproval: vi.fn(), createApproval: vi.fn(), decideApproval: vi.fn(), listTasks: vi.fn(), updateTask: vi.fn() }))
vi.mock('@/services/approvalService', () => api)
describe('approval state', () => {
  beforeEach(() => { setActivePinia(createPinia()); vi.resetAllMocks(); api.listApprovals.mockResolvedValue([]); api.listTasks.mockResolvedValue([]) })
  it('loads pending approvals and exact proposal', async () => {
    const { useApprovalStore } = await import('./approvalStore'); const store = useApprovalStore()
    api.listApprovals.mockResolvedValue([{ id: 'a', status: 'Pending', expiresAt: '2099-01-01T00:00:00Z' }])
    api.getApproval.mockResolvedValue({ id: 'a', proposedTasks: [{ dayNumber: 1, title: 'Read', description: 'Read notes' }] })
    await store.loadApprovals(); await store.open('a')
    expect(store.pendingCount).toBe(1); expect(store.current.proposedTasks[0].title).toBe('Read')
  })
  it('creates a proposal and executes only after explicit decision', async () => {
    const { useApprovalStore } = await import('./approvalStore'); const store = useApprovalStore()
    api.createApproval.mockResolvedValue({ id: 'a', status: 'Pending', proposedTasks: [] })
    api.decideApproval.mockResolvedValue({ id: 'a', status: 'Executed', createdTaskIds: ['task'] })
    await store.createProposal('workflow')
    expect(api.decideApproval).not.toHaveBeenCalled()
    await store.decide('a', 'approve')
    expect(store.current.status).toBe('Executed')
    expect(api.decideApproval).toHaveBeenCalledWith('a', 'approve', expect.any(AbortSignal))
  })
  it('disables duplicate submissions and ignores a stale response', async () => {
    const { useApprovalStore } = await import('./approvalStore'); const store = useApprovalStore()
    let finish; api.decideApproval.mockImplementation(() => new Promise(resolve => { finish = resolve }))
    const pending = store.decide('a', 'reject'); await store.decide('a', 'reject')
    expect(api.decideApproval).toHaveBeenCalledTimes(1)
    store.reset(); finish({ id: 'a', status: 'Rejected' }); await pending
    expect(store.current).toBeNull()
  })
  it('updates an owned task status', async () => {
    const { useApprovalStore } = await import('./approvalStore'); const store = useApprovalStore()
    api.listTasks.mockResolvedValue([{ id: 't', status: 'Pending' }]); api.updateTask.mockResolvedValue({ id: 't', status: 'Completed' })
    await store.loadTasks(); await store.setTaskStatus('t', 'Completed')
    expect(store.tasks[0].status).toBe('Completed')
  })
})
