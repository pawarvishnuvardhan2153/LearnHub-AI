import { authenticatedFetch, readApiResponse } from '@/services/apiClient'

async function request(path, method = 'GET', body, signal) {
  const response = await authenticatedFetch(path, { method, signal, headers: { Accept: 'application/json', ...(body ? { 'Content-Type': 'application/json' } : {}) }, ...(body ? { body: JSON.stringify(body) } : {}) })
  return readApiResponse(response)
}
export const listMemories = (signal) => request('/api/memories', 'GET', null, signal)
export const createMemory = (content, category, signal) => request('/api/memories', 'POST', { content, category }, signal)
export const updateMemory = (id, changes, signal) => request('/api/memories/' + encodeURIComponent(id), 'PATCH', changes, signal)
export const deleteMemory = (id, signal) => request('/api/memories/' + encodeURIComponent(id), 'DELETE', null, signal)
export const getMemorySettings = (signal) => request('/api/memories/settings', 'GET', null, signal)
export const setMemorySettings = (enabled, signal) => request('/api/memories/settings', 'PUT', { enabled }, signal)
