<script setup>
import { computed, onMounted, ref } from 'vue'
import { useEvaluationStore } from '@/stores/evaluationStore'
import { useDocumentStore } from '@/stores/documentStore'
import { validCaseDraft, formatMetric } from '@/utils/evaluationValidation'
const store = useEvaluationStore(), documents = useDocumentStore()
const editing = ref(null), name = ref(''), question = ref(''), expectedAnswer = ref(''), type = ref('chat'), documentIds = ref([]), enabled = ref(true)
const selected = ref([]), useJudge = ref(false), confirmDelete = ref(null), confirmJudge = ref(false)
const valid = computed(() => validCaseDraft({ name: name.value, question: question.value, expectedAnswer: expectedAnswer.value, type: type.value, documentIds: documentIds.value }))
const summary = computed(() => store.currentRun?.summary)
onMounted(async () => { await Promise.all([store.loadCases(), store.loadRuns(), documents.loadDocuments()]) })
function edit(item) { editing.value = item.id; name.value = item.name; question.value = item.question; expectedAnswer.value = item.expectedAnswer; type.value = item.type; documentIds.value = [...item.documentIds]; enabled.value = item.isEnabled }
function clear() { editing.value = null; name.value = ''; question.value = ''; expectedAnswer.value = ''; type.value = 'chat'; documentIds.value = []; enabled.value = true }
async function save() { if (!valid.value) return; const result = await store.saveCase({ name: name.value.trim(), question: question.value.trim(), expectedAnswer: expectedAnswer.value.trim(), type: type.value, documentIds: type.value === 'rag' ? documentIds.value : [], isEnabled: enabled.value }, editing.value); if (result) clear() }
async function remove() { const id = confirmDelete.value; confirmDelete.value = null; if (id) { await store.removeCase(id); selected.value = selected.value.filter(x => x !== id) } }
async function run() { if (!selected.value.length || selected.value.length > 10) return; if (useJudge.value && !confirmJudge.value) { confirmJudge.value = true; return } confirmJudge.value = false; await store.run(selected.value, useJudge.value) }
const metric = formatMetric
</script>
<template>
  <main class="auth-page"><div class="auth-card" style="max-width: 1000px; width: 100%">
    <v-btn to="/profile" variant="text" prepend-icon="mdi-arrow-left">Profile</v-btn><h1>Evaluations</h1>
    <v-alert v-if="store.error" type="error" class="mb-3">{{ store.error }}</v-alert>
    <section><h2>{{ editing ? 'Edit golden case' : 'Create golden case' }}</h2>
      <v-text-field v-model="name" label="Name" maxlength="120" /><v-textarea v-model="question" label="Question" maxlength="1000" rows="2" /><v-textarea v-model="expectedAnswer" label="Expected answer" maxlength="2000" rows="2" />
      <v-select v-model="type" :items="[{ title: 'General chat', value: 'chat' }, { title: 'RAG', value: 'rag' }]" label="Evaluation type" />
      <v-select v-if="type === 'rag'" v-model="documentIds" :items="documents.documents" item-title="fileName" item-value="id" multiple chips label="Owned documents (1–5)" />
      <v-checkbox v-model="enabled" label="Enabled" /><v-btn color="primary" :disabled="!valid || store.busy" @click="save">{{ editing ? 'Save changes' : 'Create case' }}</v-btn><v-btn v-if="editing" variant="text" @click="clear">Cancel edit</v-btn>
    </section>
    <section class="mt-6"><h2>Golden cases</h2><p>Select up to 10 enabled cases to evaluate.</p>
      <v-card v-for="item in store.cases" :key="item.id" class="pa-3 mb-2"><v-checkbox v-model="selected" :value="item.id" :disabled="!item.isEnabled || (!selected.includes(item.id) && selected.length >= 10)" :label="item.name + ' · ' + item.type" /><p>{{ item.question }}</p><v-btn variant="text" @click="edit(item)">Edit</v-btn><v-btn variant="text" color="error" @click="confirmDelete = item.id">Delete</v-btn></v-card>
      <v-checkbox v-model="useJudge" label="Use LLM judge (consumes model quota)" /><v-btn color="primary" :loading="store.busy" :disabled="store.busy || !selected.length" @click="run">Run evaluation</v-btn>
    </section>
    <section v-if="summary" class="mt-6"><h2>Latest run: {{ store.currentRun.status }}</h2><v-row><v-col cols="6" sm="3">Total: {{ summary.total }}</v-col><v-col cols="6" sm="3">Passed: {{ summary.passed }}</v-col><v-col cols="6" sm="3">Failed: {{ summary.failed }}</v-col><v-col cols="6" sm="3">Average latency: {{ metric(summary.averageLatencyMs) }} ms</v-col><v-col cols="6" sm="4">Correctness: {{ metric(summary.averageCorrectness) }}</v-col><v-col cols="6" sm="4">Groundedness: {{ metric(summary.averageGroundedness) }}</v-col><v-col cols="6" sm="4">Citation accuracy: {{ metric(summary.averageCitationAccuracy) }}</v-col></v-row>
      <v-card v-for="result in store.currentRun.results" :key="result.id" class="pa-3 mb-2"><strong>{{ result.caseName }}: {{ result.passed ? 'Passed' : 'Failed' }}</strong><p>Correctness {{ metric(result.correctnessScore) }} · Groundedness {{ metric(result.groundednessScore) }} · Citations {{ metric(result.citationScore) }} · {{ result.durationMs }} ms</p><p v-if="result.safeFailureReason">{{ result.safeFailureReason }}</p><p v-if="result.judgeJustification">{{ result.judgeJustification }}</p></v-card>
    </section>
    <section class="mt-6"><h2>Previous runs</h2><v-btn variant="text" @click="store.loadRuns()">Refresh</v-btn><v-list><v-list-item v-for="item in store.runs" :key="item.id" :title="item.status" :subtitle="new Date(item.createdAt).toLocaleString()" @click="store.openRun(item.id)" /></v-list></section>
    <v-dialog :model-value="Boolean(confirmDelete)" max-width="450"><v-card><v-card-title>Delete golden case?</v-card-title><v-card-text>Historical evaluation results will retain a snapshot.</v-card-text><v-card-actions><v-spacer /><v-btn @click="confirmDelete = null">Cancel</v-btn><v-btn color="error" @click="remove">Delete</v-btn></v-card-actions></v-card></v-dialog>
    <v-dialog v-model="confirmJudge" max-width="450"><v-card><v-card-title>Run LLM judge?</v-card-title><v-card-text>This makes extra model calls and uses your configured provider quota.</v-card-text><v-card-actions><v-spacer /><v-btn @click="confirmJudge = false">Cancel</v-btn><v-btn color="primary" @click="run">Run judge</v-btn></v-card-actions></v-card></v-dialog>
  </div></main>
</template>
