<script setup>
defineProps({ document: { type: Object, default: null }, deleting: Boolean })
const emit = defineEmits(['cancel', 'confirm'])
</script>

<template>
  <v-dialog :model-value="Boolean(document)" max-width="420" @update:model-value="!$event && emit('cancel')">
    <v-card rounded="xl">
      <v-card-title>Delete document?</v-card-title>
      <v-card-text>Delete “{{ document?.fileName }}” and its extracted pages? This cannot be undone.</v-card-text>
      <v-card-actions><v-spacer /><v-btn variant="text" :disabled="deleting" @click="emit('cancel')">Cancel</v-btn><v-btn color="error" :loading="deleting" :disabled="deleting" @click="emit('confirm')">Delete</v-btn></v-card-actions>
    </v-card>
  </v-dialog>
</template>
