import { afterEach, describe, expect, it, vi } from 'vitest'
import { createApp, h } from 'vue'
import DocumentDetails from './DocumentDetails.vue'
import DeleteDocumentDialog from './DeleteDocumentDialog.vue'
import SearchResultCard from '@/components/search/SearchResultCard.vue'

const mounted = []
function mount(component, props) {
  const host = document.createElement('div')
  document.body.append(host)
  const app = createApp(component, props)
  const passthrough = { setup(_props, { slots }) { return () => h('div', slots.default?.()) } }
  app.component('v-icon', { render: () => h('span') })
  app.component('router-link', { setup(_props, { slots }) { return () => h('a', slots.default?.()) } })
  for (const name of ['v-card', 'v-card-title', 'v-card-text', 'v-card-actions', 'v-spacer']) app.component(name, passthrough)
  app.component('v-dialog', { props: ['modelValue'], setup(props, { slots }) { return () => props.modelValue ? h('div', slots.default?.()) : null } })
  app.component('v-btn', { inheritAttrs: false, setup(_props, { attrs, slots }) { return () => h('button', { ...attrs }, slots.default?.()) } })
  app.mount(host)
  mounted.push({ app, host })
  return host
}
afterEach(() => { for (const { app, host } of mounted.splice(0)) { app.unmount(); host.remove() } })

describe('document display', () => {
  it('renders extracted text as text, not HTML', () => {
    const host = mount(DocumentDetails, { document: { fileName: 'notes.txt', sizeBytes: 30, pageCount: 1, createdAt: '2026-12-26', pages: [{ pageNumber: 1, content: '<script>alert(1)</script>' }] } })
    expect(host.querySelector('pre').textContent).toBe('<script>alert(1)</script>')
    expect(host.querySelector('script')).toBeNull()
  })

  it('requires the confirmation dialog before emitting delete', async () => {
    const confirm = vi.fn()
    const host = mount(DeleteDocumentDialog, { document: { id: 'one', fileName: 'notes.txt' }, onConfirm: confirm })
    expect(host.textContent).toContain('Delete “notes.txt”')
    expect(confirm).not.toHaveBeenCalled()
    const deleteButton = [...host.querySelectorAll('button')].find((button) => button.textContent === 'Delete')
    deleteButton.click()
    expect(confirm).toHaveBeenCalledOnce()
  })

  it('renders a matching passage as text', () => {
    const host = mount(SearchResultCard, { rank: 1, result: { chunkId: 'hit', documentId: 'doc-1', fileName: 'notes.txt', pageNumber: 2, similarity: 0.89, content: '<img src=x onerror=alert(1)>' } })
    expect(host.querySelector('.search-result-card p').textContent).toContain('<img src=x')
    expect(host.querySelector('img')).toBeNull()
  })
})
