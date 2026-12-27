<script setup>
import { useRouter } from 'vue-router'
import { onMounted } from 'vue'
import { useApprovalStore } from '@/stores/approvalStore'
import McpStatus from '@/components/settings/McpStatus.vue'
import { useAuthStore } from '@/stores/authStore'

const auth = useAuthStore()
const approvals = useApprovalStore()
onMounted(() => approvals.loadApprovals())
const router = useRouter()
async function signOut() {
  try { await auth.logout() } catch { /* local session is cleared even if server is unavailable */ }
  await router.replace('/login')
}
</script>

<template>
  <main class="auth-page">
    <div class="auth-card profile-card">
      <div class="auth-brand"><div class="brand-mark"><v-icon icon="mdi-account-outline" /></div><strong>Your profile</strong></div>
      <h1>Account details</h1>
      <dl class="profile-details">
        <div><dt>Email</dt><dd>{{ auth.currentUser?.email }}</dd></div>
        <div><dt>Role</dt><dd>{{ auth.currentUser?.role }}</dd></div>
        <div><dt>User ID</dt><dd>{{ auth.currentUser?.id }}</dd></div>
      </dl>
      <div class="profile-actions"><v-btn variant="outlined" to="/" prepend-icon="mdi-arrow-left">Back to chat</v-btn><v-btn variant="outlined" to="/study-plan" prepend-icon="mdi-calendar-text">Study plan</v-btn><v-btn variant="outlined" to="/approvals" prepend-icon="mdi-check-circle-outline">Approvals <v-badge v-if="approvals.pendingCount" :content="approvals.pendingCount" inline color="warning" /></v-btn><v-btn variant="outlined" to="/study-tasks" prepend-icon="mdi-format-list-checks">Study tasks</v-btn><v-btn variant="outlined" to="/evaluations" prepend-icon="mdi-chart-bar">Evaluations</v-btn><v-btn variant="outlined" to="/memory" prepend-icon="mdi-brain">Memory</v-btn><v-btn variant="outlined" to="/documents" prepend-icon="mdi-file-document-outline">Documents</v-btn><v-btn variant="outlined" to="/semantic-search" prepend-icon="mdi-magnify">Search</v-btn><v-btn color="primary" :loading="auth.isLoading" @click="signOut">Log out</v-btn></div>
      <McpStatus /><v-alert v-if="auth.error" type="error" variant="tonal" density="compact" class="auth-alert">{{ auth.error }}</v-alert>
    </div>
  </main>
</template>
