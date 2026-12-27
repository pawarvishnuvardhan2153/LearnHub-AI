<script setup>
import { computed } from 'vue'

const props = defineProps({ status: { type: Object, default: null }, loading: Boolean, indexing: Boolean, error: { type: String, default: null } })
const emit = defineEmits(['index', 'refresh'])
const busy = computed(() => props.indexing || props.status?.status === 'indexing')
const actionLabel = computed(() => props.status?.status === 'indexed' ? 'Re-index document' : props.status?.status === 'failed' ? 'Retry indexing' : 'Index document')
</script>

<template>
  <section class="index-panel" aria-label="Document indexing">
    <div class="index-panel-heading"><div><span>SEMANTIC INDEX</span><h2>Make this document searchable</h2></div><v-btn icon="mdi-refresh" variant="text" size="small" aria-label="Refresh index status" :loading="loading" @click="emit('refresh')" /></div>
    <div v-if="loading && !status" class="index-status" role="status"><v-progress-circular indeterminate size="19" width="2" color="primary" /> Checking index status…</div>
    <div v-else-if="busy" class="index-status" role="status"><v-progress-circular indeterminate size="19" width="2" color="primary" /> Indexing document. This may take a while…</div>
    <div v-else-if="status?.status === 'indexed'" class="index-status"><v-icon icon="mdi-check-circle-outline" color="success" size="19" /> Indexed · {{ status.chunkCount }} {{ status.chunkCount === 1 ? 'chunk' : 'chunks' }}<span v-if="status.model"> · {{ status.model }}</span></div>
    <div v-else class="index-status"><v-icon icon="mdi-file-search-outline" size="19" /> {{ status?.status === 'failed' ? 'The last indexing attempt failed.' : 'This document is not indexed yet.' }}</div>
    <v-alert v-if="status?.lastAttemptFailed && status.status === 'indexed'" type="warning" variant="tonal" density="compact" class="document-message">The last re-index attempt failed. The previous index is still available.</v-alert>
    <v-alert v-if="error" type="error" variant="tonal" density="compact" class="document-message">{{ error }}</v-alert>
    <p>Indexing prepares this document for semantic search. Re-indexing safely replaces its previous index when complete.</p>
    <v-btn color="primary" :loading="indexing" :disabled="busy || loading" @click="emit('index')">{{ actionLabel }}</v-btn>
  </section>
</template>
