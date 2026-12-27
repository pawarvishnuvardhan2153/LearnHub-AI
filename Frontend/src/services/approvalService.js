import { authenticatedFetch, readApiResponse } from '@/services/apiClient'
const json = (method, body, signal) => ({ method, signal, headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) })
export const listApprovals = (signal) => authenticatedFetch('/api/approvals', { signal }).then(readApiResponse)
export const getApproval = (id, signal) => authenticatedFetch('/api/approvals/' + encodeURIComponent(id), { signal }).then(readApiResponse)
export const createApproval = (workflowId, signal) => authenticatedFetch('/api/workflows/' + encodeURIComponent(workflowId) + '/approval-requests', json('POST', { actionType: 'create_study_tasks' }, signal)).then(readApiResponse)
export const decideApproval = (id, decision, signal) => authenticatedFetch('/api/approvals/' + encodeURIComponent(id) + '/' + decision, { method: 'POST', signal }).then(readApiResponse)
export const listTasks = (signal) => authenticatedFetch('/api/study-tasks', { signal }).then(readApiResponse)
export const updateTask = (id, status, signal) => authenticatedFetch('/api/study-tasks/' + encodeURIComponent(id), json('PATCH', { status }, signal)).then(readApiResponse)
