import { ref } from 'vue'
import { defineStore } from 'pinia'
import * as api from '@/services/evaluationService'
export const useEvaluationStore = defineStore('evaluations', () => {
  const cases = ref([]), runs = ref([]), currentRun = ref(null), busy = ref(false), error = ref(null)
  const controllers = new Set(); let epoch = 0
  function reset() { epoch++; for (const c of controllers) c.abort(); controllers.clear(); cases.value = []; runs.value = []; currentRun.value = null; busy.value = false; error.value = null }
  async function call(action, update) {
    const version = epoch, controller = new AbortController(); controllers.add(controller); busy.value = true; error.value = null
    try { const value = await action(controller.signal); if (version !== epoch || controller.signal.aborted) return null; update?.(value); return value }
    catch (cause) { if (version === epoch && !controller.signal.aborted) error.value = cause?.message || 'Evaluation request failed.'; return null }
    finally { controllers.delete(controller); if (version === epoch) busy.value = false }
  }
  const loadCases = () => call(api.listCases, value => { cases.value = value || [] })
  const loadRuns = () => call(api.listRuns, value => { runs.value = value || [] })
  async function saveCase(body, id = null) { const value = await call(signal => id ? api.updateCase(id, body, signal) : api.createCase(body, signal)); if (value) await loadCases(); return value }
  async function removeCase(id) { const value = await call(signal => api.deleteCase(id, signal)); if (!error.value) { await loadCases(); return true } return Boolean(value) }
  async function run(caseIds, useLlmJudge) { if (busy.value) return null; const value = await call(signal => api.runEvaluation({ caseIds, useLlmJudge }, signal), result => { currentRun.value = result }); if (value) await loadRuns(); return value }
  const openRun = id => call(signal => api.getRun(id, signal), value => { currentRun.value = value })
  return { cases, runs, currentRun, busy, error, loadCases, loadRuns, saveCase, removeCase, run, openRun, reset }
})
