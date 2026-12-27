<script setup>
defineProps({ message: { type: String, required: true } })
defineEmits(['dismiss'])
</script>
<template>
  <v-alert type="error" variant="tonal" closable class="app-error" @click:close="$emit('dismiss')">
    {{ message }}
  </v-alert>
</template>
