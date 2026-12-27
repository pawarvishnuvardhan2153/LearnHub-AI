import { ref } from 'vue'
import { defineStore } from 'pinia'
import * as api from '@/services/memoryService'

export const useMemoryStore = defineStore('memory', () => {
  const memories = ref([])
  const enabled = ref(false)
  const loading = ref(false)
  const error = ref(null)
  let epoch = 0
  function reset() { epoch++; memories.value = []; enabled.value = false; loading.value = false; error.value = null }
  async function load() {
    const version = epoch; loading.value = true; error.value = null
    try {
      const [items, settings] = await Promise.all([api.listMemories(), api.getMemorySettings()])
      if (version === epoch) { memories.value = items; enabled.value = Boolean(settings.enabled) }
    } catch (cause) { if (version === epoch) error.value = cause.message || 'Unable to load memories.' }
    finally { if (version === epoch) loading.value = false }
  }
  async function add(content, category = 'preference') {
    const version = epoch; error.value = null
    try { const item = await api.createMemory(content.trim(), category); if (version === epoch) memories.value.unshift(item); return version === epoch ? item : null }
    catch (cause) { if (version === epoch) error.value = cause.message; return null }
  }
  async function update(id, changes) {
    const version = epoch; error.value = null
    try { const item = await api.updateMemory(id, changes); if (version === epoch) memories.value = memories.value.map(x => x.id === id ? item : x); return version === epoch ? item : null }
    catch (cause) { if (version === epoch) error.value = cause.message; return null }
  }
  async function remove(id) {
    const version = epoch; error.value = null
    try { await api.deleteMemory(id); if (version === epoch) memories.value = memories.value.filter(x => x.id !== id); return version === epoch }
    catch (cause) { if (version === epoch) error.value = cause.message; return false }
  }
  async function setEnabled(value) {
    const version = epoch; error.value = null
    try { const result = await api.setMemorySettings(value); if (version === epoch) enabled.value = Boolean(result.enabled) }
    catch (cause) { if (version === epoch) error.value = cause.message }
  }
  return { memories, enabled, loading, error, load, add, update, remove, setEnabled, reset }
})
