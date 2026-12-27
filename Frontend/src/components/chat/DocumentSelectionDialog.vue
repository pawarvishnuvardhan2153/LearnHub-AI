<script setup>
import { computed, ref, watch } from 'vue'

const props = defineProps({ modelValue: Boolean, documents: { type: Array, default: () => [] }, selectedIds: { type: Array, default: () => [] }, loading: Boolean, error: { type: String, default: null }, chunkCounts: { type: Object, default: () => ({}) } })
const emit = defineEmits(['update:modelValue', 'save', 'refresh'])
const pending = ref([])
watch(() => props.modelValue, (open) => { if (open) pending.value = [...props.selectedIds] })
const emptyMessage = computed(() => props.error || (props.documents.length ? '' : 'No indexed documents yet. Index a document in its details page first.'))
function toggle(id) { pending.value = pending.value.includes(id) ? pending.value.filter((item) => item !== id) : [...pending.value, id] }
function save() { emit('save', pending.value); emit('update:modelValue', false) }
</script>

<template>
  <v-dialog :model-value="modelValue" max-width="520" @update:model-value="emit('update:modelValue', $event)">
    <v-card rounded="xl">
      <v-card-title>Select indexed documents</v-card-title>
      <v-card-text>
        <div v-if="loading" class="document-empty" role="status"><v-progress-circular indeterminate color="primary" /> Loading indexed documents…</div>
        <v-alert v-else-if="emptyMessage" type="info" variant="tonal">{{ emptyMessage }}</v-alert>
        <v-list v-else density="comfortable"><v-list-item v-for="document in documents" :key="document.id" :title="document.fileName" :subtitle="`${chunkCounts[document.id] || 0} indexed chunks`" @click="toggle(document.id)"><template #prepend><v-icon :icon="pending.includes(document.id) ? 'mdi-checkbox-marked' : 'mdi-checkbox-blank-outline'" color="primary" /></template></v-list-item></v-list>
      </v-card-text>
      <v-card-actions><v-btn variant="text" prepend-icon="mdi-refresh" :loading="loading" @click="emit('refresh')">Refresh</v-btn><v-spacer /><v-btn variant="text" @click="emit('update:modelValue', false)">Cancel</v-btn><v-btn color="primary" @click="save">Use selected</v-btn></v-card-actions>
    </v-card>
  </v-dialog>
</template>
