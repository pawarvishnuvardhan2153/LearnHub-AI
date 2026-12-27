<script setup>
defineProps({ result: { type: Object, required: true }, rank: { type: Number, required: true } })
</script>

<template>
  <article class="search-result-card">
    <div class="search-result-meta"><span class="search-rank">#{{ rank }}</span><strong>{{ result.fileName }}</strong><span>Page {{ result.pageNumber }}</span><span class="search-score">Similarity {{ result.similarity.toFixed(2) }}</span></div>
    <p>{{ result.content }}</p>
    <router-link :to="`/documents/${encodeURIComponent(result.documentId)}`">Open document <v-icon icon="mdi-arrow-up-right" size="16" /></router-link>
  </article>
</template>
