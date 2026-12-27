import { ref } from 'vue'
import { defineStore } from 'pinia'
import * as api from '@/services/documentService'

const newestFirst = (items) => [...items].sort((a, b) => Date.parse(b.createdAt) - Date.parse(a.createdAt))
const messageOf = (cause) => cause instanceof TypeError
  ? 'Cannot connect to the learning service. Check that the backend is running.'
  : cause?.message || 'Document request failed. Please try again.'

export const useDocumentStore = defineStore('documents', () => {
  const documents = ref([])
  const currentDocument = ref(null)
  const loading = ref(false)
  const loadingDetails = ref(false)
  const uploading = ref(false)
  const deleting = ref(false)
  const error = ref(null)
  const success = ref(null)
  const indexStatuses = ref({})
  const indexErrors = ref({})
  const statusLoadingIds = ref([])
  const indexingIds = ref([])
  const controllers = new Set()
  const statusControllers = new Map()
  let epoch = 0
  let detailController = null
  let listController = null

  function reset() {
    epoch += 1
    for (const controller of controllers) controller.abort()
    controllers.clear()
    detailController = null
    listController = null
    statusControllers.clear()
    documents.value = []
    currentDocument.value = null
    loading.value = false
    loadingDetails.value = false
    uploading.value = false
    deleting.value = false
    error.value = null
    success.value = null
    indexStatuses.value = {}
    indexErrors.value = {}
    statusLoadingIds.value = []
    indexingIds.value = []
  }

  function controller() {
    const request = new AbortController()
    controllers.add(request)
    return request
  }

  async function loadDocuments() {
    listController?.abort()
    const version = epoch
    const request = controller()
    listController = request
    loading.value = true
    error.value = null
    try {
      const result = await api.listDocuments(request.signal)
      if (version !== epoch || listController !== request) return
      documents.value = newestFirst(result)
      return documents.value
    } catch (cause) {
      if (version === epoch && listController === request && !request.signal.aborted) error.value = messageOf(cause)
      return null
    } finally {
      controllers.delete(request)
      if (version === epoch && listController === request) {
        loading.value = false
        listController = null
      }
    }
  }

  async function openDocument(id) {
    detailController?.abort()
    const version = epoch
    const request = controller()
    detailController = request
    loadingDetails.value = true
    currentDocument.value = null
    error.value = null
    try {
      const result = await api.getDocument(id, request.signal)
      if (version !== epoch || detailController !== request) return null
      currentDocument.value = result
      return result
    } catch (cause) {
      if (version === epoch && detailController === request && !request.signal.aborted) error.value = messageOf(cause)
      return null
    } finally {
      controllers.delete(request)
      if (version === epoch && detailController === request) {
        loadingDetails.value = false
        detailController = null
      }
    }
  }

  async function uploadDocument(file) {
    if (uploading.value) return null
    const version = epoch
    const request = controller()
    uploading.value = true
    error.value = null
    success.value = null
    try {
      const result = await api.uploadDocument(file, request.signal)
      if (version !== epoch) return null
      documents.value = newestFirst([result, ...documents.value.filter((item) => item.id !== result.id)])
      await loadDocuments()
      if (version === epoch) success.value = `${result.fileName} is ready in your library.`
      return result
    } catch (cause) {
      if (version === epoch && !request.signal.aborted) error.value = messageOf(cause)
      return null
    } finally {
      controllers.delete(request)
      if (version === epoch) uploading.value = false
    }
  }

  async function deleteDocument(id) {
    if (deleting.value) return false
    const version = epoch
    const request = controller()
    deleting.value = true
    error.value = null
    success.value = null
    try {
      await api.deleteDocument(id, request.signal)
      if (version !== epoch) return false
      documents.value = documents.value.filter((item) => item.id !== id)
      delete indexStatuses.value[id]
      delete indexErrors.value[id]
      if (currentDocument.value?.id === id) currentDocument.value = null
      await loadDocuments()
      if (version === epoch) success.value = 'Document deleted.'
      return true
    } catch (cause) {
      if (version === epoch && !request.signal.aborted) error.value = messageOf(cause)
      return false
    } finally {
      controllers.delete(request)
      if (version === epoch) deleting.value = false
    }
  }

  async function loadIndexStatus(id) {
    statusControllers.get(id)?.abort()
    const version = epoch
    const request = controller()
    statusControllers.set(id, request)
    statusLoadingIds.value = [...new Set([...statusLoadingIds.value, id])]
    try {
      const status = await api.getIndexStatus(id, request.signal)
      if (version !== epoch || statusControllers.get(id) !== request) return null
      indexStatuses.value[id] = status
      delete indexErrors.value[id]
      return status
    } catch (cause) {
      if (version === epoch && statusControllers.get(id) === request && !request.signal.aborted) indexErrors.value[id] = messageOf(cause)
      return null
    } finally {
      controllers.delete(request)
      if (version === epoch && statusControllers.get(id) === request) {
        statusControllers.delete(id)
        statusLoadingIds.value = statusLoadingIds.value.filter((item) => item !== id)
      }
    }
  }

  async function indexDocument(id) {
    if (indexingIds.value.includes(id) || indexStatuses.value[id]?.status === 'indexing') return null
    const version = epoch
    const request = controller()
    indexingIds.value = [...indexingIds.value, id]
    delete indexErrors.value[id]
    indexStatuses.value[id] = { ...indexStatuses.value[id], documentId: id, status: 'indexing' }
    try {
      const result = await api.indexDocument(id, request.signal)
      if (version !== epoch) return null
      statusControllers.get(id)?.abort()
      indexStatuses.value[id] = { ...indexStatuses.value[id], ...result, lastAttemptFailed: false }
      return result
    } catch (cause) {
      if (version === epoch && !request.signal.aborted) {
        indexErrors.value[id] = messageOf(cause)
        const status = await loadIndexStatus(id)
        if (version !== epoch) return null
        if (!status) indexStatuses.value[id] = { documentId: id, status: 'failed', chunkCount: 0, model: null, lastAttemptFailed: true }
        indexErrors.value[id] = messageOf(cause)
      }
      return null
    } finally {
      controllers.delete(request)
      if (version === epoch) indexingIds.value = indexingIds.value.filter((item) => item !== id)
    }
  }

  return { documents, currentDocument, loading, loadingDetails, uploading, deleting, error, success,
    indexStatuses, indexErrors, statusLoadingIds, indexingIds,
    loadDocuments, openDocument, uploadDocument, deleteDocument, loadIndexStatus, indexDocument, reset }
})
