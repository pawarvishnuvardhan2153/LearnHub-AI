<script setup>
import { onMounted, ref } from 'vue'
import { useMemoryStore } from '@/stores/memoryStore'
const memory = useMemoryStore()
const content = ref('')
const category = ref('preference')
onMounted(() => memory.load())
async function save() { if (await memory.add(content.value, category.value)) content.value = '' }
async function remove(id) { if (window.confirm('Delete this memory?')) await memory.remove(id) }
async function edit(item) {
  const value = window.prompt('Edit memory', item.content)
  if (value !== null) await memory.update(item.id, { content: value })
}
</script>
<template>
  <main class="documents-page"><div class="documents-shell">
    <nav class="documents-nav"><router-link to="/" class="documents-brand">LearnHub AI</router-link><v-btn to="/profile" variant="text">Profile</v-btn></nav>
    <header class="documents-heading"><h1>Memory settings</h1><p>Save preferences and learning goals only when you choose. Memory is off by default. Deleting memory stops future use but does not change past answers.</p></header>
    <v-alert v-if="memory.error" type="error">{{ memory.error }}</v-alert>
    <v-switch :model-value="memory.enabled" label="Use saved memories in future chats" :disabled="memory.loading" @update:model-value="memory.setEnabled" />
    <v-progress-circular v-if="memory.loading" indeterminate />
    <form @submit.prevent="save"><v-text-field v-model="content" label="Memory" :maxlength="500" /><v-select v-model="category" :items="[{ title: 'Preference', value: 'preference' }, { title: 'Learning goal', value: 'learningGoal' }]" label="Category" /><v-btn type="submit" color="primary" :disabled="content.trim().length < 3">Add memory</v-btn></form>
    <p v-if="!memory.loading && !memory.memories.length">No memories saved yet.</p>
    <v-card v-for="item in memory.memories" :key="item.id" class="ma-2 pa-3"><p>{{ item.content }}</p><small>{{ item.category }}</small><v-switch :model-value="item.isEnabled" label="Enabled" @update:model-value="memory.update(item.id, { isEnabled: $event })" /><v-btn variant="text" @click="edit(item)">Edit</v-btn><v-btn variant="text" color="error" @click="remove(item.id)">Delete</v-btn></v-card>
  </div></main>
</template>
