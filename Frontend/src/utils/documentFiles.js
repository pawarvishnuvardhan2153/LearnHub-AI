export const MAX_DOCUMENT_BYTES = 5 * 1024 * 1024
const types = {
  pdf: ['application/pdf'],
  txt: ['text/plain'],
  md: ['text/markdown', 'text/plain', 'text/x-markdown'],
}
const canonical = { pdf: 'application/pdf', txt: 'text/plain', md: 'text/markdown' }

export function validateDocumentFile(file) {
  if (!file) return 'Choose a PDF, TXT, or Markdown file.'
  const extension = file.name.split('.').pop()?.toLowerCase()
  if (!types[extension] || (file.type && !types[extension].includes(file.type.toLowerCase()))) {
    return 'Choose a PDF, TXT, or Markdown file with a matching file type.'
  }
  if (!file.size) return 'The file is empty.'
  if (file.size > MAX_DOCUMENT_BYTES) return 'The file must be 5 MB or smaller.'
  return ''
}

export function prepareDocumentFile(file) {
  const validation = validateDocumentFile(file)
  if (validation) throw new Error(validation)
  const extension = file.name.split('.').pop().toLowerCase()
  if (file.type && file.type !== 'text/x-markdown') return file
  return new File([file], file.name, { type: canonical[extension], lastModified: file.lastModified })
}

export function formatBytes(bytes) {
  if (bytes < 1024) return `${bytes} B`
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`
}
