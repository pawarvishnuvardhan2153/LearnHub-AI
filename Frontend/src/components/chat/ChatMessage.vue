<script setup>
import { computed, ref } from 'vue'
import MarkdownIt from 'markdown-it'
import DOMPurify from 'dompurify'
import hljs from 'highlight.js/lib/core'
import javascript from 'highlight.js/lib/languages/javascript'
import typescript from 'highlight.js/lib/languages/typescript'
import csharp from 'highlight.js/lib/languages/csharp'
import xml from 'highlight.js/lib/languages/xml'
import json from 'highlight.js/lib/languages/json'
import css from 'highlight.js/lib/languages/css'
import StreamingIndicator from './StreamingIndicator.vue'
import DocumentSourceCard from './DocumentSourceCard.vue'
import ToolActivity from './ToolActivity.vue'

const props = defineProps({ message: { type: Object, required: true }, highlightedSourceLabel: { type: String, default: null } })
const emit = defineEmits(['source-click', 'open-source', 'save-memory'])
const copied = ref(false)
const copiedCode = ref(false)
hljs.registerLanguage('javascript', javascript)
hljs.registerLanguage('js', javascript)
hljs.registerLanguage('typescript', typescript)
hljs.registerLanguage('ts', typescript)
hljs.registerLanguage('csharp', csharp)
hljs.registerLanguage('cs', csharp)
hljs.registerLanguage('html', xml)
hljs.registerLanguage('json', json)
hljs.registerLanguage('css', css)
const md = new MarkdownIt({
  html: false,
  linkify: true,
  breaks: true,
  highlight(code, language) {
    const escaped = new MarkdownIt().utils.escapeHtml(code)
    const result = language && hljs.getLanguage(language) ? hljs.highlight(code, { language, ignoreIllegals: true }).value : escaped
    return `<div class="code-block"><button type="button" class="code-copy" aria-label="Copy code">Copy code</button><pre class="hljs"><code>${result}</code></pre></div>`
  },
})
const citationLabels = computed(() => (props.message.citations || []).map((source) => source.label).filter((label) => /^S[0-9]+$/.test(label)))
function linkifyCitationLabels(text) {
  let output = text
  for (const label of citationLabels.value) {
    output = output.replace(new RegExp(`\\[${label}\\](?!\\()`, 'g'), `[${label}](#citation-${label})`)
  }
  return output
}
md.validateLink = (url) => {
  if (/^#citation-S[0-9]+$/.test(url)) return true
  return /^(https?:|mailto:)/i.test(url)
}
const rendered = computed(() => DOMPurify.sanitize(md.render(linkifyCitationLabels(props.message.content)), { USE_PROFILES: { html: true } }))
const sourcePreview = ref(null)
function onCitationClick(event) {
  const anchor = event.target.closest('a')
  const match = anchor?.getAttribute('href')?.match(/^#citation-(S[0-9]+)$/)
  if (!match) return
  event.preventDefault()
  sourcePreview.value = props.message.citations?.find((item) => item.label === match[1]) || null
  emit('source-click', match[1])
  requestAnimationFrame(() => document.getElementById(`source-${props.message.id}-${match[1]}`)?.scrollIntoView({ behavior: 'smooth', block: 'center' }))
}
async function copy(text) {
  try { await navigator.clipboard.writeText(text); copied.value = true; window.setTimeout(() => copied.value = false, 1400) } catch { copied.value = false }
}
async function handleCodeCopy(event) {
  const button = event.target.closest('.code-copy')
  const code = button?.nextElementSibling?.querySelector('code')?.textContent
  if (!code) return
  try { await navigator.clipboard.writeText(code); button.textContent = 'Copied'; copiedCode.value = true; window.setTimeout(() => { if (button.isConnected) button.textContent = 'Copy code'; copiedCode.value = false }, 1400) } catch { copiedCode.value = false }
}
</script>

<template>
  <article class="message-row" :class="`message-${message.role}`">
    <div class="message-avatar" :aria-label="message.role === 'assistant' ? 'LearnHub AI' : 'You'">
      <v-icon :icon="message.role === 'assistant' ? 'mdi-creation' : 'mdi-account-outline'" size="18" />
    </div>
    <div class="message-body" :id="`message-${message.id}`">
      <div class="message-meta"><span>{{ message.role === 'assistant' ? 'LearnHub AI' : 'You' }}</span>
        <span v-if="message.status === 'cancelled'" class="message-state">Stopped</span>
        <button v-if="message.content" class="icon-button copy-response" :aria-label="copied ? 'Copied response' : 'Copy response'" @click="copy(message.content)"><v-icon :icon="copied ? 'mdi-check' : 'mdi-content-copy'" size="16" /></button>
      </div>
      <v-btn v-if="message.role === 'user' && message.content" size="x-small" variant="text" @click="emit('save-memory', message.content)">Save as memory</v-btn>
      <ToolActivity v-if="message.role === 'assistant'" :items="message.toolActivity || []" />
      <StreamingIndicator v-if="message.status === 'streaming' && !message.content" />
      <div v-if="message.content" class="markdown-content" v-html="rendered" @click="handleCodeCopy($event); onCitationClick($event)"></div>
      <span v-if="message.status === 'streaming' && message.content" class="typing-caret" aria-label="Streaming"></span>
      <div v-if="message.role === 'assistant' && message.citations?.length" class="message-sources">
        <div class="message-sources-heading">Sources</div>
        <DocumentSourceCard v-for="source in message.citations" :key="`${message.id}-${source.label}`" :source="source" :message-id="message.id" :highlighted="highlightedSourceLabel === source.label" :unavailable="source.documentUnavailable" @open="emit('open-source', $event)" />
      </div>
      <div v-if="sourcePreview" class="source-preview" role="status"><strong>{{ sourcePreview.label }} · {{ sourcePreview.fileName }} · Page {{ sourcePreview.pageNumber }}</strong><p>{{ sourcePreview.excerpt }}</p></div>
    </div>
  </article>
</template>
