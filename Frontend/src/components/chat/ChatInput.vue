<script setup>
import { computed, ref, watch } from 'vue'

const props = defineProps({ generating: Boolean, disabled: Boolean })
const emit = defineEmits(['send', 'stop'])
const draft = ref('')
const area = ref(null)
const canSend = computed(() => Boolean(draft.value.trim()) && !props.generating && !props.disabled)
function submit() {
  if (!canSend.value) return
  emit('send', draft.value)
  draft.value = ''
  requestAnimationFrame(resize)
}
function onKeydown(event) {
  if (event.key === 'Enter' && !event.shiftKey && !event.isComposing) { event.preventDefault(); submit() }
}
function resize() {
  if (!area.value) return
  area.value.style.height = 'auto'
  area.value.style.height = `${Math.min(area.value.scrollHeight, 180)}px`
}
watch(draft, resize)
</script>

<template>
  <div class="composer-shell">
    <div class="composer-box">
      <textarea ref="area" v-model="draft" aria-label="Message LearnHub AI" placeholder="Ask anything you’re learning…" rows="1" :disabled="generating || disabled" @keydown="onKeydown" />
      <button v-if="generating" class="send-button stop-button" aria-label="Stop generating" @click="emit('stop')"><v-icon icon="mdi-stop" size="19" /></button>
      <button v-else class="send-button" :class="{ enabled: canSend }" :disabled="!canSend" aria-label="Send message" @click="submit"><v-icon icon="mdi-arrow-up" size="21" /></button>
    </div>
    <div class="composer-hint"><span><kbd>Enter</kbd> to send <span class="hint-dot">·</span> <kbd>Shift + Enter</kbd> for a new line</span><span class="assistant-note"><v-icon icon="mdi-creation" size="13" /> Answers are AI generated</span></div>
  </div>
</template>
