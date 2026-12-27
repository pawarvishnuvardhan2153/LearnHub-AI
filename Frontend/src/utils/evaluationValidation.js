export function validCaseDraft({ name, question, expectedAnswer, type, documentIds }) {
  const count = documentIds?.length || 0
  return name?.trim().length >= 2 && name.trim().length <= 120
    && question?.trim().length >= 3 && question.trim().length <= 1000
    && expectedAnswer?.trim().length >= 1 && expectedAnswer.trim().length <= 2000
    && (type === 'chat' && count === 0 || type === 'rag' && count >= 1 && count <= 5)
}
export const formatMetric = value => value == null ? 'Unavailable' : Number(value).toFixed(1)
