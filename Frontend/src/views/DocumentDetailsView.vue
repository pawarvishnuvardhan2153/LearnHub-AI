<script setup>
import { computed, onUnmounted, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { useDocumentStore } from '@/stores/documentStore'
import DocumentDetails from '@/components/documents/DocumentDetails.vue'
import DeleteDocumentDialog from '@/components/documents/DeleteDocumentDialog.vue'
import DocumentIndexPanel from '@/components/documents/DocumentIndexPanel.vue'

const route = useRoute()
const router = useRouter()
const library = useDocumentStore()
const deleteTarget = ref(null)
const document = computed(() => library.currentDocument?.id === route.params.id ? library.currentDocument : null)
const indexStatus = computed(() => library.indexStatuses[String(route.params.id)] || null)
const indexing = computed(() => library.indexingIds.includes(String(route.params.id)))
const statusLoading = computed(() => library.statusLoadingIds.includes(String(route.params.id)))
const indexError = computed(() => library.indexErrors[String(route.params.id)] || null)
watch(() => route.params.id, (id) => {
  if (id) {
    library.openDocument(String(id))
    library.loadIndexStatus(String(id))
  }
}, { immediate: true })
let statusPoll = null
watch([() => route.params.id, () => indexStatus.value?.status, indexing], ([id, status, localIndexing]) => {
  if (statusPoll) clearInterval(statusPoll)
  statusPoll = status === 'indexing' && !localIndexing && id
    ? window.setInterval(() => { if (!library.statusLoadingIds.includes(String(id))) library.loadIndexStatus(String(id)) }, 2500) : null
}, { immediate: true })
onUnmounted(() => { if (statusPoll) clearInterval(statusPoll) })

async function confirmDelete() {
  if (!deleteTarget.value) return
  const deleted = await library.deleteDocument(deleteTarget.value.id)
  if (deleted) await router.replace('/documents')
}
</script>

<template>
  <main class="documents-page">
    <div class="documents-shell">
      <nav class="documents-nav" aria-label="Document navigation"><router-link to="/documents" class="documents-brand"><span class="brand-mark"><v-icon icon="mdi-lightbulb-on-outline" /></span><strong>LearnHub <em>AI</em></strong></router-link><div><v-btn variant="text" to="/semantic-search" prepend-icon="mdi-magnify">Search</v-btn><v-btn variant="text" to="/documents" prepend-icon="mdi-arrow-left">Documents</v-btn></div></nav>
      <div v-if="library.loadingDetails" class="document-empty" role="status"><v-progress-circular indeterminate color="primary" /> Loading document…</div>
      <template v-else-if="document"><div class="document-detail-actions"><v-btn variant="outlined" color="error" prepend-icon="mdi-delete-outline" :disabled="indexing || indexStatus?.status === 'indexing'" @click="deleteTarget = document">Delete document</v-btn></div><DocumentIndexPanel :status="indexStatus" :loading="statusLoading" :indexing="indexing" :error="indexError" @index="library.indexDocument(document.id)" @refresh="library.loadIndexStatus(document.id)" /><DocumentDetails :document="document" /></template>
      <div v-else class="document-empty"><v-icon icon="mdi-file-question-outline" size="34" /><strong>Document unavailable</strong><span>{{ library.error || 'This document could not be found.' }}</span><v-btn to="/documents" color="primary" variant="text">Back to documents</v-btn></div>
      <DeleteDocumentDialog :document="deleteTarget" :deleting="library.deleting" @cancel="deleteTarget = null" @confirm="confirmDelete" />
    </div>
  </main>
</template>
