import { computed, ref } from 'vue'
import { defineStore } from 'pinia'
import * as api from '@/services/approvalService'
export const useApprovalStore = defineStore('approvals', () => {
  const approvals = ref([]), tasks = ref([]), current = ref(null), busy = ref(false), error = ref(null)
  const pendingCount = computed(() => approvals.value.filter(x => x.status?.toLowerCase() === 'pending' && Date.parse(x.expiresAt) > Date.now()).length)
  const controllers = new Set(); let epoch = 0
  function reset() { epoch++; for (const c of controllers) c.abort(); controllers.clear(); approvals.value = []; tasks.value = []; current.value = null; busy.value = false; error.value = null }
  async function call(action, update) {
    const version = epoch, controller = new AbortController(); controllers.add(controller); busy.value = true; error.value = null
    try { const value = await action(controller.signal); if (version !== epoch || controller.signal.aborted) return null; update?.(value); return value }
    catch (cause) { if (version === epoch && !controller.signal.aborted) error.value = cause?.message || 'Request failed.'; return null }
    finally { controllers.delete(controller); if (version === epoch) busy.value = false }
  }
  const loadApprovals = () => call(api.listApprovals, value => { approvals.value = value || [] })
  const open = id => call(signal => api.getApproval(id, signal), value => { current.value = value })
  async function createProposal(workflowId) { const value = await call(signal => api.createApproval(workflowId, signal), result => { current.value = result }); if (value) await loadApprovals(); return value }
  async function decide(id, action) { if (busy.value || !['approve', 'reject'].includes(action)) return null; const value = await call(signal => api.decideApproval(id, action, signal), result => { current.value = result }); if (value) { await loadApprovals(); await loadTasks() } else if (error.value) { const message = error.value; await loadApprovals(); await open(id); error.value = message } return value }
  const loadTasks = () => call(api.listTasks, value => { tasks.value = value || [] })
  async function setTaskStatus(id, status) { if (busy.value) return null; const value = await call(signal => api.updateTask(id, status, signal), result => { tasks.value = tasks.value.map(x => x.id === id ? result : x) }); return value }
  return { approvals, tasks, current, busy, error, pendingCount, loadApprovals, open, createProposal, decide, loadTasks, setTaskStatus, reset }
})
