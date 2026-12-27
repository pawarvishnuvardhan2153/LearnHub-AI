<script setup>
import { formatBytes } from '@/utils/documentFiles'

defineProps({ document: { type: Object, required: true } })
</script>

<template>
  <article class="document-details">
    <div class="document-detail-heading"><span class="document-card-icon"><v-icon icon="mdi-file-document-outline" size="25" /></span><div><h1>{{ document.fileName }}</h1><p>{{ formatBytes(document.sizeBytes) }} · {{ document.pageCount }} {{ document.pageCount === 1 ? 'page' : 'pages' }} · Uploaded {{ new Date(document.createdAt).toLocaleDateString() }}</p></div></div>
    <div v-if="!document.pages?.length" class="document-empty">No extracted text is available.</div>
    <section v-for="page in document.pages" :key="page.pageNumber" class="document-page">
      <h2>Page {{ page.pageNumber }}</h2>
      <pre>{{ page.content }}</pre>
    </section>
  </article>
</template>
