<script setup>
import { computed, ref } from 'vue'
import DocumentCard from './DocumentCard.vue'

const props = defineProps({ documents: { type: Array, required: true }, loading: Boolean })
const emit = defineEmits(['delete'])
const search = ref('')
const visible = computed(() => props.documents.filter((item) => item.fileName.toLocaleLowerCase().includes(search.value.trim().toLocaleLowerCase())))
</script>

<template>
  <section class="document-library" aria-label="Your documents">
    <div class="document-list-heading"><div><h2>Your documents</h2><p>Open a document to read its extracted text.</p></div><span>{{ documents.length }} saved</span></div>
    <v-text-field v-model="search" class="document-search" label="Search by filename" prepend-inner-icon="mdi-magnify" variant="outlined" density="comfortable" hide-details clearable />
    <div v-if="loading && !documents.length" class="document-empty" role="status"><v-progress-circular indeterminate color="primary" size="27" /> Loading documents…</div>
    <div v-else-if="!visible.length" class="document-empty"><v-icon icon="mdi-file-document-multiple-outline" size="32" /><strong>{{ search ? 'No matching documents' : 'Your library is empty' }}</strong><span>{{ search ? 'Try another filename.' : 'Upload a document to see it here.' }}</span></div>
    <div v-else class="document-grid"><DocumentCard v-for="document in visible" :key="document.id" :document="document" @delete="emit('delete', $event)" /></div>
  </section>
</template>
