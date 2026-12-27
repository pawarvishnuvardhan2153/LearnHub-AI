<script setup>
import { nextTick, ref, watch } from 'vue'
import ChatMessage from './ChatMessage.vue'
import ChatInput from './ChatInput.vue'

const props = defineProps({ conversation: { type: Object, default: null }, generating: Boolean, loading: Boolean, chatMode: { type: String, default: 'chat' }, selectedDocuments: { type: Array, default: () => [] }, availableDocuments: { type: Array, default: () => [] }, documentLoading: Boolean, retrievalLoading: Boolean, highlightedSourceLabel: { type: String, default: null }, toolsEnabled: Boolean })
const emit = defineEmits(['send', 'stop', 'source-click', 'mode-change', 'select-documents', 'remove-document', 'open-source', 'tools-change', 'save-memory'])
const scroller = ref(null)
let pinnedToBottom = true
function onScroll() {
  const element = scroller.value
  if (element) pinnedToBottom = element.scrollHeight - element.scrollTop - element.clientHeight < 100
}
watch(() => props.conversation?.messages?.map((message) => message.content).join(''), async () => {
  if (!pinnedToBottom) return
  await nextTick()
  if (scroller.value) scroller.value.scrollTop = scroller.value.scrollHeight
}, { flush: 'post' })
watch(() => props.conversation?.id, async () => { pinnedToBottom = true; await nextTick(); if (scroller.value) scroller.value.scrollTop = scroller.value.scrollHeight })
const suggestions = [
  { icon: 'mdi-code-braces', text: 'Explain dependency injection in C#', category: 'BACKEND' },
  { icon: 'mdi-shield-check-outline', text: 'What are SOLID principles?', category: 'CONCEPTS' },
  { icon: 'mdi-vuejs', text: 'Explain Vue 3 reactivity', category: 'FRONTEND' },
  { icon: 'mdi-graph-outline', text: 'What is Retrieval-Augmented Generation?', category: 'AI & DATA' },
]
</script>

<template>
  <section class="chat-window">
    <header class="chat-header"><div class="header-title-wrap"><span class="header-kicker">LEARNING ASSISTANT</span><h1>{{ conversation?.title || 'A space to figure things out' }}</h1></div><div class="online-badge"><span></span>Ready to help</div></header>
    <div ref="scroller" class="conversation-scroller" @scroll="onScroll">
      <div v-if="loading" class="conversation-loading" role="status"><v-progress-circular indeterminate color="primary" size="28" width="2" /><span>Loading conversation…</span></div>
      <div v-else-if="!conversation?.messages?.length" class="welcome-screen">
        <div class="welcome-sparkle"><v-icon icon="mdi-creation" size="23" /></div>
        <div class="welcome-eyebrow">YOUR PERSONAL STUDY PARTNER</div>
        <h2>Curiosity looks good<br /><em>on you.</em></h2>
        <p>Pick something you’re curious about. We’ll unpack it together, one clear idea at a time.</p>
        <div class="suggestion-grid">
          <button v-for="suggestion in suggestions" :key="suggestion.text" class="suggestion-card" :disabled="generating || loading" @click="emit('send', suggestion.text)">
            <span class="suggestion-icon"><v-icon :icon="suggestion.icon" size="19" /></span><span class="suggestion-copy"><small>{{ suggestion.category }}</small><strong>{{ suggestion.text }}</strong></span><v-icon class="suggestion-arrow" icon="mdi-arrow-up-right" size="17" />
          </button>
        </div>
        <div class="welcome-footnote"><span></span>Built for the questions that make you think</div>
      </div>
      <div v-else class="message-list">
        <ChatMessage v-for="message in conversation.messages" :key="message.id" :message="message" :highlighted-source-label="highlightedSourceLabel" @source-click="emit('source-click', $event)" @open-source="emit('open-source', $event)" @save-memory="emit('save-memory', $event)" />
      </div>
    </div>
    <footer class="chat-footer">
      <div class="chat-mode-bar">
        <v-btn-toggle :model-value="chatMode" mandatory density="compact" color="primary" @update:model-value="emit('mode-change', $event)"><v-btn value="chat" size="small" prepend-icon="mdi-chat-outline">Normal chat</v-btn><v-btn value="rag" size="small" prepend-icon="mdi-file-search-outline">Document chat</v-btn></v-btn-toggle>
        <v-btn v-if="chatMode === 'rag'" variant="outlined" size="small" :loading="documentLoading" @click="emit('select-documents')">Choose documents</v-btn>
      </div>
      <v-switch :model-value="toolsEnabled" label="Allow read-only tools for this chat" density="compact" @update:model-value="emit('tools-change', $event)" />
      <div v-if="chatMode === 'rag'" class="chat-document-selection">
        <span v-if="!selectedDocuments.length" class="chat-document-hint">Select indexed documents to ask questions about them.</span>
        <v-chip v-for="document in selectedDocuments" :key="document.id" closable size="small" @click:close="emit('remove-document', document.id)">{{ document.fileName }}</v-chip>
      </div>
      <div v-if="chatMode === 'rag' && !availableDocuments.length && !documentLoading" class="chat-document-hint">No indexed documents are available. Open a document and index it first.</div>
      <div v-if="retrievalLoading" class="retrieval-loading" role="status"><v-progress-circular indeterminate size="16" width="2" color="primary" /> Finding relevant passages…</div>
      <ChatInput :generating="generating" :disabled="loading || (chatMode === 'rag' && !selectedDocuments.length)" @send="emit('send', $event)" @stop="emit('stop')" />
    </footer>
  </section>
</template>
