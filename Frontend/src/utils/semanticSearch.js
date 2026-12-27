export const MAX_QUERY_CHARACTERS = 1000
export const MAX_TOP_K = 20

export function validateSearch(query, topK) {
  const text = String(query || '').trim()
  if (!text) return 'Enter a search query.'
  if (text.length > MAX_QUERY_CHARACTERS) return `Keep your query under ${MAX_QUERY_CHARACTERS} characters.`
  if (!Number.isInteger(Number(topK)) || Number(topK) < 1 || Number(topK) > MAX_TOP_K) {
    return `Choose between 1 and ${MAX_TOP_K} results.`
  }
  return ''
}
