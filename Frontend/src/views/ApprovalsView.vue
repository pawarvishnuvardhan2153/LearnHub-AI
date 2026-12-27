<script setup>
import { computed, onMounted, ref } from 'vue'
import { useApprovalStore } from '@/stores/approvalStore'
const store = useApprovalStore(), confirm = ref(false)
const expired = computed(() => store.current && Date.parse(store.current.expiresAt) <= Date.now())
onMounted(() => store.loadApprovals())
async function approve() { confirm.value = false; if (store.current) await store.decide(store.current.id, 'approve') }
async function reject() { if (store.current) await store.decide(store.current.id, 'reject') }
</script>
<template>
  <main class="auth-page"><div class="auth-card" style="max-width: 900px; width: 100%">
    <v-btn to="/profile" variant="text" prepend-icon="mdi-arrow-left">Profile</v-btn><h1>Approvals</h1>
    <v-alert v-if="store.error" type="error" class="mb-3">{{ store.error }}</v-alert>
    <v-btn variant="outlined" :loading="store.busy" @click="store.loadApprovals()">Refresh</v-btn>
    <v-list><v-list-item v-for="item in store.approvals" :key="item.id" :title="item.actionType + ' · ' + item.status" :subtitle="'Expires ' + new Date(item.expiresAt).toLocaleString()" @click="store.open(item.id)" /></v-list>
    <section v-if="store.current" class="mt-4"><h2>Proposed study tasks</h2><p>Status: {{ store.current.status }} · Expires {{ new Date(store.current.expiresAt).toLocaleString() }}</p>
      <v-card v-for="task in store.current.proposedTasks" :key="task.dayNumber" class="pa-3 mb-2"><strong>Day {{ task.dayNumber }}: {{ task.title }}</strong><p>{{ task.description }}</p></v-card>
      <v-alert v-if="expired && store.current.status.toLowerCase() === 'pending'" type="warning">This approval has expired.</v-alert>
      <div v-if="store.current.status.toLowerCase() === 'pending' && !expired" class="d-flex ga-2"><v-btn color="primary" :disabled="store.busy" @click="confirm = true">Approve exact tasks</v-btn><v-btn variant="outlined" :disabled="store.busy" @click="reject">Reject</v-btn></div>
      <v-alert v-if="store.current.status.toLowerCase() === 'executed'" type="success">{{ store.current.createdTaskIds.length }} tasks created. <router-link to="/study-tasks">View tasks</router-link></v-alert>
    </section>
    <v-dialog v-model="confirm" max-width="500"><v-card><v-card-title>Confirm task creation</v-card-title><v-card-text>Approve and create exactly the tasks shown above?</v-card-text><v-card-actions><v-spacer /><v-btn @click="confirm = false">Cancel</v-btn><v-btn color="primary" :disabled="store.busy" @click="approve">Approve</v-btn></v-card-actions></v-card></v-dialog>
  </div></main>
</template>
