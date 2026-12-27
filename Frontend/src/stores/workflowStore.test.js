import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
const api = vi.hoisted(() => ({ createStudyPlan: vi.fn(), listWorkflows: vi.fn(), getWorkflow: vi.fn(), getCheckpoints: vi.fn(), resumeWorkflow: vi.fn(), cancelWorkflow: vi.fn() }))
vi.mock('@/services/workflowService', () => api)
describe('study plan workflow state', () => {
  beforeEach(() => { setActivePinia(createPinia()); vi.resetAllMocks(); api.listWorkflows.mockResolvedValue([]); api.getWorkflow.mockResolvedValue({ summary: { id: 'one', status: 'Completed' }, result: { id: 'one', status: 'completed', plan: [] } }); api.getCheckpoints.mockResolvedValue({ workflowId: 'one', checkpoints: [] }) })
  it('generates and loads history', async () => {
    const { useWorkflowStore } = await import('./workflowStore')
    const store = useWorkflowStore()
    api.createStudyPlan.mockResolvedValue({ id: 'one', status: 'completed', plan: [] })
    api.listWorkflows.mockResolvedValue([{ id: 'one', status: 'Completed' }])
    await store.generate({ topic: 'ASP.NET', days: 1, documentIds: ['doc'] })
    expect(store.result.id).toBe('one')
    expect(store.history).toHaveLength(1)
    expect(api.createStudyPlan).toHaveBeenCalledWith(expect.any(Object), expect.any(String), expect.any(AbortSignal))
  })
  it('shows a safe error after generation failure', async () => {
    const { useWorkflowStore } = await import('./workflowStore')
    const store = useWorkflowStore()
    api.createStudyPlan.mockRejectedValue(new Error('Unavailable'))
    await store.generate({ topic: 'ASP.NET', days: 1, documentIds: ['doc'] })
    expect(store.error).toBe('Unavailable')
    expect(store.loading).toBe(false)
  })
  it('ignores a stale result after account reset', async () => {
    const { useWorkflowStore } = await import('./workflowStore')
    const store = useWorkflowStore()
    let finish
    api.createStudyPlan.mockImplementation(() => new Promise(resolve => { finish = resolve }))
    const pending = store.generate({ topic: 'ASP.NET', days: 1, documentIds: ['doc'] })
    store.reset()
    finish({ id: 'old-account' })
    await pending
    expect(store.result).toBeNull()
    expect(store.history).toEqual([])
  })
  it('loads checkpoints and resumes an eligible workflow', async () => {
    const { useWorkflowStore } = await import('./workflowStore')
    const store = useWorkflowStore()
    api.getCheckpoints.mockResolvedValue({ checkpoints: [{ stepNumber: 1, stepName: 'RetrieveDocuments' }] })
    api.resumeWorkflow.mockResolvedValue({ id: 'one', status: 'completed' })
    await store.open('one')
    expect(store.checkpoints).toHaveLength(1)
    await store.change('one', 'resume')
    expect(api.resumeWorkflow).toHaveBeenCalledWith('one', expect.any(AbortSignal))
  })
  it('sends a cancellation for an owned workflow', async () => {
    const { useWorkflowStore } = await import('./workflowStore')
    const store = useWorkflowStore()
    api.cancelWorkflow.mockResolvedValue({ id: 'one', status: 'cancelled' })
    await store.change('one', 'cancel')
    expect(api.cancelWorkflow).toHaveBeenCalledOnce()
  })
  it('cancels an active request', async () => {
    const { useWorkflowStore } = await import('./workflowStore')
    const store = useWorkflowStore()
    let signal
    api.createStudyPlan.mockImplementation((request, key, inputSignal) => { signal = inputSignal; return new Promise(() => {}) })
    store.generate({ topic: 'ASP.NET', days: 1, documentIds: ['doc'] })
    store.cancel()
    expect(signal.aborted).toBe(true)
    expect(store.loading).toBe(false)
  })
})
