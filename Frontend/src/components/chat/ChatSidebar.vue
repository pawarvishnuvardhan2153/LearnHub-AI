<script setup>
import { computed, ref } from 'vue'
import { useChatStore } from '@/stores/chatStore'
import { useAuthStore } from '@/stores/authStore'
import { useRouter } from 'vue-router'

const emit = defineEmits(['navigate', 'open'])
const chat = useChatStore()
const auth = useAuthStore()
const router = useRouter()
const search = ref('')
const renameTarget = ref(null)
const renameTitle = ref('')
const deleteTarget = ref(null)
const visibleConversations = computed(() => {
  const query = search.value.trim().toLocaleLowerCase()
  return [...chat.conversations]
    .sort((a, b) => Date.parse(b.updatedAt) - Date.parse(a.updatedAt))
    .filter((conversation) => !query || conversation.title.toLocaleLowerCase().includes(query))
})

async function newChat() {
  try {
    const conversation = await chat.createConversation()
    search.value = ''
    emit('open', conversation.id)
    emit('navigate')
  } catch { /* store exposes the request error */ }
}

function openRename(conversation) {
  renameTarget.value = conversation
  renameTitle.value = conversation.title
}

async function saveRename() {
  if (!renameTarget.value) return
  try {
    await chat.renameConversation(renameTarget.value.id, renameTitle.value)
    renameTarget.value = null
  } catch { /* keep the dialog open so the user can retry */ }
}

async function confirmDelete() {
  if (!deleteTarget.value) return
  const deletingActive = chat.activeConversationId === deleteTarget.value.id
  try {
    await chat.deleteConversation(deleteTarget.value.id)
    deleteTarget.value = null
    if (deletingActive) {
      emit('open', null)
      emit('navigate')
    }
  } catch { /* preserve the dialog and conversation on failure */ }
}

async function signOut() {
  try { await auth.logout() } catch { /* local session is cleared even if the API is unavailable */ }
  await router.replace('/login')
}
</script>

<template>
  <aside class="sidebar-content">
    <div class="brand-lockup">
      <div class="brand-mark"><v-icon icon="mdi-lightbulb-on-outline" size="22" /></div>
      <div><strong>LearnHub<span> AI</span></strong><small>YOUR LEARNING SPACE</small></div>
    </div>
    <v-btn class="new-chat-button" color="primary" size="small" prepend-icon="mdi-plus" rounded="lg" :loading="chat.loadingConversations" @click="newChat">New chat</v-btn>
    <router-link class="sidebar-nav-link" to="/documents" @click="emit('navigate')"><v-icon icon="mdi-file-document-multiple-outline" size="18" /> Documents</router-link>
    <router-link class="sidebar-nav-link" to="/semantic-search" @click="emit('navigate')"><v-icon icon="mdi-magnify" size="18" /> Semantic Search</router-link>
    <v-text-field v-model="search" class="conversation-search" density="compact" variant="outlined" prepend-inner-icon="mdi-magnify" placeholder="Search conversations" aria-label="Search conversations" hide-details clearable />
    <div class="history-heading"><span>RECENT</span><span v-if="visibleConversations.length">{{ visibleConversations.length }}</span></div>
    <nav class="chat-history" aria-label="Recent conversations">
      <div v-if="chat.loadingConversations && !chat.conversations.length" class="history-loading"><v-progress-circular indeterminate size="18" width="2" /> Loading conversations…</div>
      <p v-else-if="!visibleConversations.length" class="history-empty">{{ search ? 'No conversations match your search.' : 'Your saved conversations will appear here.' }}</p>
      <div v-for="conversation in visibleConversations" :key="conversation.id" class="history-row" :class="{ active: conversation.id === chat.activeConversationId }">
        <button class="history-item" :aria-current="conversation.id === chat.activeConversationId ? 'page' : undefined" @click="emit('open', conversation.id); emit('navigate')">
          <v-icon icon="mdi-message-text-outline" size="18" /><span>{{ conversation.title }}</span>
        </button>
        <button class="history-action" :aria-label="`Rename ${conversation.title}`" title="Rename conversation" @click.stop="openRename(conversation)"><v-icon icon="mdi-pencil-outline" size="16" /></button>
        <button class="history-action delete-action" :aria-label="`Delete ${conversation.title}`" title="Delete conversation" @click.stop="deleteTarget = conversation"><v-icon icon="mdi-delete-outline" size="16" /></button>
      </div>
    </nav>
    <div class="sidebar-footer">
      <v-menu location="top">
        <template #activator="{ props }">
          <button class="user-menu-button" v-bind="props" aria-label="Open user menu">
            <span class="footer-orbit"><v-icon icon="mdi-account-outline" size="19" /></span>
            <span class="user-menu-label"><strong>{{ auth.currentUser?.email }}</strong><small>{{ auth.currentUser?.role || 'Account' }}</small></span>
            <v-icon icon="mdi-dots-vertical" size="18" />
          </button>
        </template>
        <v-list density="compact">
          <v-list-item prepend-icon="mdi-account-outline" title="Profile" to="/profile" />
          <v-list-item prepend-icon="mdi-logout" title="Log out" @click="signOut" />
        </v-list>
      </v-menu>
    </div>

    <v-dialog v-model="renameTarget" max-width="400">
      <v-card rounded="xl">
        <v-card-title>Rename conversation</v-card-title>
        <v-card-text><v-text-field v-model="renameTitle" label="Conversation title" autofocus @keydown.enter="saveRename" /></v-card-text>
        <v-card-actions><v-spacer /><v-btn variant="text" @click="renameTarget = null">Cancel</v-btn><v-btn color="primary" :disabled="!renameTitle.trim()" @click="saveRename">Save</v-btn></v-card-actions>
      </v-card>
    </v-dialog>
    <v-dialog v-model="deleteTarget" max-width="400">
      <v-card rounded="xl">
        <v-card-title>Delete conversation?</v-card-title>
        <v-card-text>This will permanently delete “{{ deleteTarget?.title }}” and its messages.</v-card-text>
        <v-card-actions><v-spacer /><v-btn variant="text" @click="deleteTarget = null">Cancel</v-btn><v-btn color="error" @click="confirmDelete">Delete</v-btn></v-card-actions>
      </v-card>
    </v-dialog>
  </aside>
</template>
