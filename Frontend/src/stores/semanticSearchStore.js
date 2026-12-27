import { ref } from 'vue'
import { defineStore } from 'pinia'
import { semanticSearch } from '@/services/semanticSearchService'
import { validateSearch } from '@/utils/semanticSearch'

export const useSemanticSearchStore = defineStore('semanticSearch', () => {
  const query = ref('')
  const topK = ref(5)
  const documentId = ref(null)
  const results = ref([])
  const loading = ref(false)
  const hasSearched = ref(false)
  const error = ref(null)
  let currentRequest = null
  let version = 0

  function reset() {
    version += 1
    currentRequest?.abort()
    currentRequest = null
    query.value = ''
    topK.value = 5
    documentId.value = null
    results.value = []
    loading.value = false
    hasSearched.value = false
    error.value = null
  }

  async function search() {
    currentRequest?.abort()
    const requestVersion = ++version
    currentRequest = null
    error.value = validateSearch(query.value, topK.value)
    results.value = []
    hasSearched.value = false
    if (error.value) { loading.value = false; return null }
    const controller = new AbortController()
    currentRequest = controller
    loading.value = true
    try {
      const found = await semanticSearch({ query: query.value, topK: topK.value, documentId: documentId.value }, controller.signal)
      if (requestVersion !== version || controller.signal.aborted) return null
      results.value = found
      hasSearched.value = true
      return found
    } catch (cause) {
      if (requestVersion === version && !controller.signal.aborted) error.value = cause instanceof TypeError
        ? 'Cannot connect to the learning service. Check that the backend is running.'
        : cause?.message || 'Search failed. Please try again.'
      return null
    } finally {
      if (requestVersion === version) {
        currentRequest = null
        loading.value = false
      }
    }
  }

  return { query, topK, documentId, results, loading, hasSearched, error, search, reset }
})
