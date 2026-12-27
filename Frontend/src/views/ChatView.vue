<script setup>
import { computed, onMounted, onUnmounted, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { useDisplay } from 'vuetify'
import { useChatStore } from '@/stores/chatStore'
import ChatSidebar from '@/components/chat/ChatSidebar.vue'
import ChatWindow from '@/components/chat/ChatWindow.vue'
import AppError from '@/components/common/AppError.vue'
import DocumentSelectionDialog from '@/components/chat/DocumentSelectionDialog.vue'
import { useDocumentStore } from '@/stores/documentStore'
import { useMemoryStore } from '@/stores/memoryStore'

const chat = useChatStore()
const documents = useDocumentStore()
const memory = useMemoryStore()
async function saveMemory(text) { if (window.confirm('Save this text as a memory for future chats?')) { const saved = await memory.add(text); if (saved) window.alert('Memory saved. Enable memory in settings to use it in prompts.') } }
const route = useRoute()
const router = useRouter()
const { width } = useDisplay()
const isDesktop = computed(() => width.value > 700)
const drawer = ref(isDesktop.value)
const initialized = ref(false)
const creatingConversationForSend = ref(false)
const conversation = computed(() => chat.currentConversation)
const documentDialog = ref(false)
const selectedDocuments = computed(() => chat.availableIndexedDocuments.filter((item) => chat.selectedDocumentIds.includes(item.id)))
const chunkCounts = computed(() => Object.fromEntries(Object.entries(documents.indexStatuses).map(([id, value]) => [id, value.chunkCount])))
function openSource(id) {
  if (/^[0-9a-f]{8}-[0-9a-f]{4}-[1-8][0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/i.test(String(id))) router.push(`/documents/${encodeURIComponent(id)}`)
}
function onKeydown(event) {
  if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'k') {
    event.preventDefault()
    createAndOpenConversation()
  }
}
onMounted(() => window.addEventListener('keydown', onKeydown))
onUnmounted(() => window.removeEventListener('keydown', onKeydown))
watch(isDesktop, (desktop) => { drawer.value = desktop }, { immediate: true })

async function restoreRouteConversation(id) {
  if (!id) {
    chat.activeConversationId = null
    return
  }
  const opened = await chat.openConversation(String(id))
  if (!opened && String(route.params.id || '') === String(id)) await router.replace('/')
}

onMounted(async () => {
  await chat.loadConversations()
  initialized.value = true
  if (route.params.id) await restoreRouteConversation(route.params.id)
})
watch(() => route.params.id, (id) => {
  if (initialized.value) restoreRouteConversation(id)
})

async function openConversation(id) {
  if (!id) return router.push('/')
  if (String(route.params.id || '') === String(id)) return restoreRouteConversation(id)
  return router.push(`/chat/${encodeURIComponent(id)}`)
}

async function createAndOpenConversation() {
  try {
    const created = await chat.createConversation()
    await openConversation(created.id)
  } catch { /* the store exposes the request error */ }
}

function onSidebarNavigate() {
  if (!isDesktop.value) drawer.value = false
}

async function sendMessage(content) {
  if (creatingConversationForSend.value) return
  if (!chat.currentConversation) {
    creatingConversationForSend.value = true
    try {
      const created = await chat.createConversation()
      await router.push(`/chat/${encodeURIComponent(created.id)}`)
    } catch (cause) {
      chat.error = cause instanceof Error ? cause.message : 'Unable to create a conversation.'
      return
    } finally {
      creatingConversationForSend.value = false
    }
  }
  await chat.sendMessage(content)
}
</script>

<template>
  <div class="app-shell">
    <v-navigation-drawer v-model="drawer" :permanent="isDesktop" :temporary="!isDesktop" width="278" class="app-sidebar">
      <ChatSidebar @navigate="onSidebarNavigate" @open="openConversation" />
    </v-navigation-drawer>
    <v-main class="main-panel">
      <button class="mobile-menu icon-button" aria-label="Open conversation menu" @click="drawer = true"><v-icon icon="mdi-menu" /></button>
      <AppError v-if="chat.error" :message="chat.error" @dismiss="chat.error = null" />
      <ChatWindow :conversation="conversation" :generating="chat.isGenerating" :loading="chat.loadingMessages || creatingConversationForSend" :chat-mode="chat.chatMode" :tools-enabled="chat.toolsEnabled" :selected-documents="selectedDocuments" :available-documents="chat.availableIndexedDocuments" :document-loading="documents.loading" :retrieval-loading="chat.retrievalLoading" :highlighted-source-label="chat.highlightedSourceLabel" @send="sendMessage" @stop="chat.stopGeneration()" @mode-change="chat.setChatMode" @tools-change="chat.toolsEnabled = $event" @save-memory="saveMemory" @select-documents="documentDialog = true; chat.refreshIndexedDocuments()" @remove-document="chat.removeDocument" @source-click="chat.highlightSource" @open-source="openSource" />
      <DocumentSelectionDialog v-model="documentDialog" :documents="chat.availableIndexedDocuments" :selected-ids="chat.selectedDocumentIds" :loading="documents.loading" :chunk-counts="chunkCounts" @refresh="chat.refreshIndexedDocuments()" @save="chat.selectedDocumentIds = $event" />
    </v-main>
  </div>
</template>
