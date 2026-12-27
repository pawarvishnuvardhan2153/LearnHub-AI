import { authenticatedFetch, readApiResponse } from '@/services/apiClient'

export const getMcpStatus = (signal) => authenticatedFetch('/api/mcp/status', { signal }).then(readApiResponse)
export const getMcpTools = (signal) => authenticatedFetch('/api/mcp/tools', { signal }).then(readApiResponse)
export const listWorkflows = (signal) => authenticatedFetch('/api/workflows', { signal }).then(readApiResponse)
export const getWorkflow = (id, signal) => authenticatedFetch('/api/workflows/' + encodeURIComponent(id), { signal }).then(readApiResponse)
export const getCheckpoints = (id, signal) => authenticatedFetch('/api/workflows/' + encodeURIComponent(id) + '/checkpoints', { signal }).then(readApiResponse)
export const resumeWorkflow = (id, signal) => authenticatedFetch('/api/workflows/' + encodeURIComponent(id) + '/resume', { method: 'POST', signal }).then(readApiResponse)
export const cancelWorkflow = (id, signal) => authenticatedFetch('/api/workflows/' + encodeURIComponent(id) + '/cancel', { method: 'POST', signal }).then(readApiResponse)
export const createStudyPlan = (request, key, signal) => authenticatedFetch('/api/workflows/study-plan', {
  method: 'POST', signal, headers: { 'Content-Type': 'application/json', 'Idempotency-Key': key }, body: JSON.stringify(request),
}).then(readApiResponse)
