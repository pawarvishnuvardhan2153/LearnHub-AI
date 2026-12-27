<script setup>
import { ref } from 'vue'
import { formatBytes, validateDocumentFile } from '@/utils/documentFiles'

const props = defineProps({ uploading: Boolean })
const emit = defineEmits(['upload'])
const fileInput = ref(null)
const selected = ref(null)
const validationError = ref('')
const dragging = ref(false)

function selectFile(file) {
  if (props.uploading) return
  validationError.value = validateDocumentFile(file)
  selected.value = validationError.value ? null : file
}
function pick(event) {
  selectFile(event.target.files?.[0])
  event.target.value = ''
}
function drop(event) {
  dragging.value = false
  selectFile(event.dataTransfer?.files?.[0])
}
function clear() {
  selected.value = null
  validationError.value = ''
}
function submit() {
  if (selected.value) emit('upload', selected.value)
}
defineExpose({ clear })
</script>

<template>
  <section class="document-upload" aria-label="Upload a document">
    <div class="document-drop-zone" :class="{ dragging }" @dragenter.prevent="dragging = true" @dragover.prevent="dragging = true" @dragleave.prevent="dragging = false" @drop.prevent="drop">
      <div class="document-drop-icon"><v-icon icon="mdi-cloud-upload-outline" size="27" /></div>
      <strong>Drop a document here</strong>
      <span>PDF, TXT, or Markdown · up to 5 MB</span>
      <input ref="fileInput" class="sr-only" type="file" accept=".pdf,.txt,.md,application/pdf,text/plain,text/markdown" aria-label="Choose document" @change="pick" />
      <v-btn variant="outlined" color="primary" size="small" :disabled="uploading" @click="fileInput?.click()">Choose file</v-btn>
    </div>
    <v-alert v-if="validationError" type="error" variant="tonal" density="compact" class="document-message">{{ validationError }}</v-alert>
    <div v-if="selected" class="selected-document">
      <v-icon icon="mdi-file-document-outline" color="primary" />
      <span><strong>{{ selected.name }}</strong><small>{{ formatBytes(selected.size) }}</small></span>
      <v-btn icon="mdi-close" aria-label="Remove selected file" variant="text" size="small" :disabled="uploading" @click="clear" />
      <v-btn color="primary" size="small" :disabled="uploading" :loading="uploading" @click="submit">Upload</v-btn>
    </div>
    <div v-if="uploading" class="document-progress" role="status"><v-progress-circular indeterminate size="20" width="2" color="primary" /> Uploading and processing your document…</div>
  </section>
</template>
