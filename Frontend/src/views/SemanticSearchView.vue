<script setup>
import { computed, onMounted } from 'vue'
import { useDocumentStore } from '@/stores/documentStore'
import { useSemanticSearchStore } from '@/stores/semanticSearchStore'
import SearchResultCard from '@/components/search/SearchResultCard.vue'
import { MAX_QUERY_CHARACTERS, MAX_TOP_K } from '@/utils/semanticSearch'

const library = useDocumentStore()
const search = useSemanticSearchStore()
const documentOptions = computed(() => [
  { title: 'All indexed documents', value: null },
  ...library.documents.map((item) => ({ title: item.fileName, value: item.id })),
])
onMounted(() => library.loadDocuments())
</script>

<template>
  <main class="documents-page">
    <div class="documents-shell">
      <nav class="documents-nav" aria-label="Main navigation"><router-link to="/" class="documents-brand"><span class="brand-mark"><v-icon icon="mdi-lightbulb-on-outline" /></span><strong>LearnHub <em>AI</em></strong></router-link><div><v-btn variant="text" to="/" prepend-icon="mdi-message-text-outline">Chat</v-btn><v-btn variant="text" to="/documents" prepend-icon="mdi-file-document-outline">Documents</v-btn></div></nav>
      <header class="documents-heading"><span>FIND THE RIGHT PASSAGE</span><h1>Semantic Search</h1><p>Search by meaning across your indexed documents.</p></header>
      <section class="semantic-search-form">
        <form @submit.prevent="search.search()">
          <v-textarea v-model="search.query" label="What are you looking for?" placeholder="For example: How does dependency injection improve testing?" variant="outlined" rows="3" auto-grow :maxlength="MAX_QUERY_CHARACTERS + 1" />
          <div class="semantic-search-options"><v-select v-model="search.documentId" :items="documentOptions" item-title="title" item-value="value" label="Document" variant="outlined" density="comfortable" :loading="library.loading" /><v-text-field v-model.number="search.topK" label="Number of results" type="number" min="1" :max="MAX_TOP_K" variant="outlined" density="comfortable" /></div>
          <v-alert v-if="library.error" type="warning" variant="tonal" density="compact" class="document-message">Document filter unavailable: {{ library.error }}</v-alert>
          <v-alert v-if="search.error" type="error" variant="tonal" density="compact" class="document-message">{{ search.error }}</v-alert>
          <div class="semantic-search-actions"><span>Similarity ranks passages by closeness in meaning. It is not answer accuracy.</span><v-btn type="submit" color="primary" prepend-icon="mdi-magnify" :loading="search.loading">Search</v-btn></div>
        </form>
      </section>
      <section class="semantic-results" aria-label="Search results">
        <div v-if="search.loading" class="document-empty" role="status"><v-progress-circular indeterminate color="primary" /> Searching indexed passages…</div>
        <div v-else-if="search.hasSearched && !search.results.length" class="document-empty"><v-icon icon="mdi-text-search" size="32" /><strong>No matching passages</strong><span>Try different wording or another document.</span></div>
        <div v-else-if="!search.hasSearched" class="document-empty"><v-icon icon="mdi-text-search" size="32" /><strong>Search your documents</strong><span>Enter a question or concept to find related passages.</span></div>
        <template v-else><h2>{{ search.results.length }} {{ search.results.length === 1 ? 'result' : 'results' }}</h2><div class="search-result-list"><SearchResultCard v-for="(result, index) in search.results" :key="result.chunkId" :result="result" :rank="index + 1" /></div></template>
      </section>
    </div>
  </main>
</template>
