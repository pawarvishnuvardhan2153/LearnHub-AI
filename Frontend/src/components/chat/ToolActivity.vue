<script setup>
defineProps({ items: { type: Array, default: () => [] } })
const label = (name) => ({ calculate: 'Calculator', get_current_datetime: 'Date and time', list_my_documents: 'Document list', search_my_documents: 'Document search', list_my_conversations: 'Conversation list' })[name] || 'Tool'
</script>
<template><details v-if="items.length" class="tool-activity"><summary>Tool activity ({{ items.length }})</summary><div v-for="item in items" :key="item.executionId">{{ label(item.toolName) }} {{ item.status === 'running' ? 'running' : item.status === 'failed' ? 'failed' : 'completed' }}</div></details></template>
