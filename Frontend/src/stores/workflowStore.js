import { ref } from 'vue'
import { defineStore } from 'pinia'
import * as api from '@/services/workflowService'
export const useWorkflowStore = defineStore('workflows', () => {
  const result = ref(null), detail = ref(null), checkpoints = ref([]), history = ref([]), loading = ref(false), error = ref(null)
  const controllers = new Set(); let epoch = 0, active = null
  function cancel() { active?.abort(); active = null; loading.value = false }
  function reset() { epoch++; for (const c of controllers) c.abort(); controllers.clear(); cancel(); result.value = null; detail.value = null; checkpoints.value = []; history.value = []; error.value = null }
  function controller() { const c = new AbortController(); controllers.add(c); return c }
  async function generate(request) {
    cancel(); const version = ++epoch, c = controller(); active = c; loading.value = true; error.value = null; result.value = null; detail.value = null
    try { const value = await api.createStudyPlan(request, crypto.randomUUID(), c.signal)
      if (version !== epoch || active !== c) return null
      result.value = value; await open(value.id); await loadHistory(); return value
    } catch (cause) { if (version === epoch && !c.signal.aborted) error.value = cause?.message || 'Could not generate the plan.'; return null }
    finally { controllers.delete(c); if (version === epoch && active === c) { loading.value = false; active = null } }
  }
  async function loadHistory() {
    const version = epoch, c = controller()
    try { const value = await api.listWorkflows(c.signal); if (version === epoch && !c.signal.aborted) history.value = value || [] }
    catch (cause) { if (version === epoch && !c.signal.aborted) error.value = cause?.message || 'Could not load workflow history.' }
    finally { controllers.delete(c) }
  }
  async function open(id) {
    const version = epoch, c = controller()
    try { const [value, saved] = await Promise.all([api.getWorkflow(id, c.signal), api.getCheckpoints(id, c.signal)])
      if (version === epoch && !c.signal.aborted) { detail.value = value; result.value = value?.result || null; checkpoints.value = saved?.checkpoints || []; return value } }
    catch (cause) { if (version === epoch && !c.signal.aborted) error.value = cause?.message || 'Could not load the workflow.' }
    finally { controllers.delete(c) }
    return null
  }
  async function change(id, action) {
    if (loading.value || !['resume', 'cancel'].includes(action)) return null
    const version = epoch, c = controller(); active = c; loading.value = true; error.value = null
    try { const value = action === 'resume' ? await api.resumeWorkflow(id, c.signal) : await api.cancelWorkflow(id, c.signal)
      if (version === epoch && active === c) { await open(id); await loadHistory(); return value } }
    catch (cause) { if (version === epoch && !c.signal.aborted) { error.value = cause?.message || 'Workflow action failed.'; await open(id) } }
    finally { controllers.delete(c); if (version === epoch && active === c) { active = null; loading.value = false } }
    return null
  }
  return { result, detail, checkpoints, history, loading, error, generate, cancel, reset, loadHistory, open, change }
})
