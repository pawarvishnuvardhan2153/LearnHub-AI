<script setup>
import { onMounted, ref } from 'vue'
import { useDocumentStore } from '@/stores/documentStore'
import DocumentUpload from '@/components/documents/DocumentUpload.vue'
import DocumentList from '@/components/documents/DocumentList.vue'
import DeleteDocumentDialog from '@/components/documents/DeleteDocumentDialog.vue'

const library = useDocumentStore()
const upload = ref(null)
const deleteTarget = ref(null)
onMounted(() => library.loadDocuments())

async function uploadFile(file) {
  const result = await library.uploadDocument(file)
  if (result) upload.value?.clear()
}
async function confirmDelete() {
  if (!deleteTarget.value) return
  const deleted = await library.deleteDocument(deleteTarget.value.id)
  if (deleted) deleteTarget.value = null
}
</script>

<template>
  <main class="documents-page">
    <div class="documents-shell">
      <nav class="documents-nav" aria-label="Main navigation"><router-link to="/" class="documents-brand"><span class="brand-mark"><v-icon icon="mdi-lightbulb-on-outline" /></span><strong>LearnHub <em>AI</em></strong></router-link><div><v-btn variant="text" to="/" prepend-icon="mdi-message-text-outline">Chat</v-btn><v-btn variant="text" to="/semantic-search" prepend-icon="mdi-magnify">Search</v-btn><v-btn variant="text" to="/profile" prepend-icon="mdi-account-outline">Profile</v-btn></div></nav>
      <header class="documents-heading"><span>YOUR LEARNING LIBRARY</span><h1>Documents</h1><p>Keep notes and source material together. Open a file to read its extracted text by page.</p></header>
      <v-alert v-if="library.error" type="error" variant="tonal" density="compact" closable class="document-message" @click:close="library.error = null">{{ library.error }}</v-alert>
      <v-alert v-if="library.success" type="success" variant="tonal" density="compact" closable class="document-message" @click:close="library.success = null">{{ library.success }}</v-alert>
      <DocumentUpload ref="upload" :uploading="library.uploading" @upload="uploadFile" />
      <DocumentList :documents="library.documents" :loading="library.loading" @delete="deleteTarget = $event" />
      <DeleteDocumentDialog :document="deleteTarget" :deleting="library.deleting" @cancel="deleteTarget = null" @confirm="confirmDelete" />
    </div>
  </main>
</template>
