<script setup>
import { computed, onMounted, ref } from 'vue'
import { useDocumentStore } from '@/stores/documentStore'
import { useWorkflowStore } from '@/stores/workflowStore'
import { useApprovalStore } from '@/stores/approvalStore'
const documents = useDocumentStore(), workflows = useWorkflowStore(), approvals = useApprovalStore()
const topic = ref(''), days = ref(7), selected = ref([])
const indexed = computed(() => documents.documents.filter(d => documents.indexStatuses[d.id]?.status === 'indexed'))
const valid = computed(() => topic.value.trim().length >= 2 && topic.value.trim().length <= 120 && Number.isInteger(Number(days.value)) && Number(days.value) >= 1 && Number(days.value) <= 30 && selected.value.length >= 1 && selected.value.length <= 5)
onMounted(async () => { await documents.loadDocuments(); await Promise.all(documents.documents.map(d => documents.loadIndexStatus(d.id))); await workflows.loadHistory() })
function submit() { if (valid.value) workflows.generate({ topic: topic.value.trim(), days: Number(days.value), documentIds: selected.value }) }
async function propose() { if (workflows.detail) await approvals.createProposal(workflows.detail.summary.id); if (workflows.detail) await workflows.open(workflows.detail.summary.id) }
</script>
<template>
  <main class="auth-page"><div class="auth-card" style="max-width: 900px; width: 100%">
    <v-btn variant="text" to="/profile" prepend-icon="mdi-arrow-left">Profile</v-btn><h1>Study plan</h1>
    <v-text-field v-model="topic" label="Learning topic" maxlength="120" />
    <v-text-field v-model.number="days" label="Number of days" type="number" min="1" max="30" />
    <v-select v-model="selected" :items="indexed" item-title="fileName" item-value="id" multiple chips label="Indexed documents (1–5)" :hint="indexed.length ? 'Select documents for your plan' : 'Index a document on the Documents page first'" persistent-hint />
    <div class="d-flex ga-2 mt-4"><v-btn color="primary" :disabled="!valid || workflows.loading" :loading="workflows.loading" @click="submit">Generate plan</v-btn><v-btn v-if="workflows.loading" variant="outlined" @click="workflows.cancel()">Cancel request</v-btn></div>
    <v-progress-linear v-if="workflows.loading" indeterminate class="mt-4" aria-label="Generating study plan" />
    <v-alert v-if="workflows.error" type="error" class="mt-4">{{ workflows.error }}</v-alert>
    <v-alert v-if="approvals.error" type="error" class="mt-4">{{ approvals.error }}</v-alert>
    <section v-if="workflows.detail" class="mt-6"><h2>Workflow status: {{ workflows.detail.summary.status }}</h2>
      <p>Current step: {{ workflows.detail.currentStep }} of 3</p><p v-if="workflows.detail.failureReasonCode">Failure: {{ workflows.detail.failureReasonCode }}</p>
      <v-alert v-if="workflows.detail.summary.status === 'AwaitingApproval'" type="info">Awaiting your approval. <router-link :to="'/approvals'">Review exact tasks</router-link></v-alert>
      <div class="d-flex ga-2"><v-btn v-if="workflows.detail.recoverable" :disabled="workflows.loading" @click="workflows.change(workflows.detail.summary.id, 'resume')">Resume</v-btn><v-btn v-if="['Running', 'Failed'].includes(workflows.detail.summary.status)" :disabled="workflows.loading" variant="outlined" @click="workflows.change(workflows.detail.summary.id, 'cancel')">Cancel workflow</v-btn></div>
      <h3>Saved checkpoints</h3><p v-if="!workflows.checkpoints.length">No checkpoints saved yet.</p><v-list><v-list-item v-for="point in workflows.checkpoints" :key="point.stepNumber" :title="point.stepNumber + '. ' + point.stepName" :subtitle="new Date(point.createdAt).toLocaleString()" /></v-list>
    </section>
    <section v-if="workflows.result" class="mt-6"><h2>{{ workflows.result.topic }} — {{ workflows.result.days }} days</h2>
      <v-card v-for="step in workflows.result.steps" :key="step.stepNumber" variant="tonal" class="mb-2 pa-2">{{ step.stepNumber }}. {{ step.stepName }}: {{ step.status }}</v-card>
      <v-card v-for="day in workflows.result.plan" :key="day.day" class="mb-4 pa-4"><h3>Day {{ day.day }}: {{ day.title }}</h3><ul><li v-for="activity in day.activities" :key="activity">{{ activity }}</li></ul><div v-for="source in day.sources" :key="source.documentId + ':' + source.pageNumber"><router-link :to="'/documents/' + source.documentId">{{ source.fileName }}, page {{ source.pageNumber }}</router-link></div></v-card>
      <v-btn v-if="workflows.detail?.summary.status === 'Completed' && !workflows.detail.approvalId" color="primary" :disabled="approvals.busy" @click="propose">Create study tasks proposal</v-btn>
      <v-btn v-if="workflows.detail?.approvalId" to="/approvals" variant="outlined">Review approval</v-btn>
    </section>
    <section class="mt-6"><h2>Previous runs</h2><v-btn variant="text" @click="workflows.loadHistory()">Refresh history</v-btn><v-list><v-list-item v-for="run in workflows.history" :key="run.id" :title="run.workflowType + ' · ' + run.status" :subtitle="new Date(run.createdAt).toLocaleString()" @click="workflows.open(run.id)" /></v-list></section>
  </div></main>
</template>
