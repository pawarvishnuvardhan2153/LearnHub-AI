<script setup>
import { computed } from 'vue'
import { formatBytes } from '@/utils/documentFiles'

const props = defineProps({ document: { type: Object, required: true } })
const emit = defineEmits(['delete'])
const icon = computed(() => props.document.contentType === 'application/pdf' ? 'mdi-file-pdf-box' : props.document.fileName.toLowerCase().endsWith('.md') ? 'mdi-language-markdown' : 'mdi-file-document-outline')
const date = computed(() => new Date(props.document.createdAt).toLocaleDateString())
</script>

<template>
  <article class="document-card">
    <router-link class="document-card-link" :to="`/documents/${encodeURIComponent(document.id)}`">
      <span class="document-card-icon"><v-icon :icon="icon" size="24" /></span>
      <span class="document-card-copy"><strong>{{ document.fileName }}</strong><small>{{ formatBytes(document.sizeBytes) }} · {{ document.pageCount }} {{ document.pageCount === 1 ? 'page' : 'pages' }} · {{ date }}</small></span>
      <v-icon icon="mdi-chevron-right" size="20" />
    </router-link>
    <v-btn icon="mdi-delete-outline" variant="text" size="small" :aria-label="`Delete ${document.fileName}`" @click="emit('delete', document)" />
  </article>
</template>
