<script setup>
import { onMounted, onUnmounted, ref } from 'vue'
import { getMcpStatus, getMcpTools } from '@/services/workflowService'
const status = ref(null), tools = ref([]), error = ref(null), loading = ref(false)
let controller = null
async function refresh() {
  controller?.abort(); const request = new AbortController(); controller = request; loading.value = true; error.value = null
  try { const [state, list] = await Promise.all([getMcpStatus(request.signal), getMcpTools(request.signal)])
    if (controller === request) { status.value = state; tools.value = list.tools || [] } }
  catch (cause) { if (!request.signal.aborted) error.value = cause?.message || 'MCP status is unavailable.' }
  finally { if (controller === request) loading.value = false }
}
onMounted(refresh)
onUnmounted(() => controller?.abort())
</script>
<template>
  <section class="mt-6" aria-label="MCP status">
    <h2>MCP tools</h2>
    <p v-if="status">{{ status.enabled ? 'Enabled' : 'Disabled' }} · {{ status.connected ? 'Connected' : 'Disconnected' }} · {{ status.serverName }}</p>
    <v-btn variant="outlined" :loading="loading" @click="refresh">Refresh status</v-btn>
    <v-alert v-if="error" type="error" class="mt-2">{{ error }}</v-alert>
    <v-list v-if="tools.length"><v-list-item v-for="tool in tools" :key="tool.name" :title="tool.name" :subtitle="tool.description" /></v-list>
  </section>
</template>
