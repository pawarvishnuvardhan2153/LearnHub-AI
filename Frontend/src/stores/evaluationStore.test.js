import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
const api = vi.hoisted(() => ({ listCases: vi.fn(), listRuns: vi.fn(), createCase: vi.fn(), updateCase: vi.fn(), deleteCase: vi.fn(), runEvaluation: vi.fn(), getRun: vi.fn() }))
vi.mock('@/services/evaluationService', () => api)
describe('evaluation state', () => {
  beforeEach(() => { setActivePinia(createPinia()); vi.resetAllMocks(); api.listCases.mockResolvedValue([]); api.listRuns.mockResolvedValue([]) })
  it('loads cases, runs, and actual dashboard metrics', async () => {
    const { useEvaluationStore } = await import('./evaluationStore'); const store = useEvaluationStore()
    api.listCases.mockResolvedValue([{ id: 'c', name: 'Case' }]); api.listRuns.mockResolvedValue([{ id: 'r' }])
    api.getRun.mockResolvedValue({ id: 'r', summary: { total: 1, passed: 1, averageCorrectness: null } })
    await store.loadCases(); await store.loadRuns(); await store.openRun('r')
    expect(store.cases).toHaveLength(1); expect(store.runs).toHaveLength(1); expect(store.currentRun.summary.averageCorrectness).toBeNull()
  })
  it('runs selected cases with the explicit judge flag', async () => {
    const { useEvaluationStore } = await import('./evaluationStore'); const store = useEvaluationStore()
    api.runEvaluation.mockResolvedValue({ id: 'r', status: 'Completed', results: [] })
    await store.run(['c'], true)
    expect(api.runEvaluation).toHaveBeenCalledWith({ caseIds: ['c'], useLlmJudge: true }, expect.any(AbortSignal))
  })
  it('shows failures and ignores stale account responses', async () => {
    const { useEvaluationStore } = await import('./evaluationStore'); const store = useEvaluationStore()
    api.runEvaluation.mockRejectedValue(new Error('Unavailable'))
    await store.run(['c'], false); expect(store.error).toBe('Unavailable')
    let finish; api.listCases.mockImplementation(() => new Promise(resolve => { finish = resolve }))
    const pending = store.loadCases(); store.reset(); finish([{ id: 'old' }]); await pending
    expect(store.cases).toEqual([])
  })
})
