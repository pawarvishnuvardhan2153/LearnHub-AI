<script setup>
import { onMounted } from 'vue'
import { useApprovalStore } from '@/stores/approvalStore'
const store = useApprovalStore()
onMounted(() => store.loadTasks())
</script>
<template>
  <main class="auth-page"><div class="auth-card" style="max-width: 850px; width: 100%">
    <v-btn to="/profile" variant="text" prepend-icon="mdi-arrow-left">Profile</v-btn><h1>Study tasks</h1>
    <v-alert v-if="store.error" type="error">{{ store.error }}</v-alert>
    <v-btn variant="outlined" :loading="store.busy" @click="store.loadTasks()">Refresh</v-btn>
    <v-card v-for="task in store.tasks" :key="task.id" class="pa-4 my-3"><p class="text-caption">Workflow {{ task.workflowId }} · Day {{ task.dayNumber }}</p><h2>{{ task.title }}</h2><p>{{ task.description }}</p><v-btn :disabled="store.busy" variant="outlined" @click="store.setTaskStatus(task.id, task.status === 'Completed' ? 'Pending' : 'Completed')">{{ task.status === 'Completed' ? 'Mark pending' : 'Mark completed' }}</v-btn></v-card>
    <p v-if="!store.busy && !store.tasks.length">No study tasks yet.</p>
  </div></main>
</template>
