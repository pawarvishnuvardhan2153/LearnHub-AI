<script setup>
defineProps({ source: { type: Object, required: true }, messageId: { type: String, required: true }, highlighted: Boolean, unavailable: Boolean })
const emit = defineEmits(['open'])
</script>

<template>
  <article class="source-card" :class="{ highlighted, unavailable }" :id="`source-${messageId}-${source.label}`">
    <header><span class="source-label">{{ source.label }}</span><strong>{{ source.fileName }}</strong><span>Page {{ source.pageNumber }}</span></header>
    <p>{{ source.excerpt }}</p>
    <small v-if="unavailable">Original document is unavailable. This saved excerpt is still shown.</small>
    <button v-else-if="/^[0-9a-f]{8}-[0-9a-f]{4}-[1-8][0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/i.test(source.documentId || '')" class="source-open" @click="emit('open', source.documentId)">Open document <v-icon icon="mdi-arrow-up-right" size="15" /></button>
    <small v-else>Original document link is unavailable.</small>
  </article>
</template>
