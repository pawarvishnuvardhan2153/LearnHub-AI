/**
 * @typedef {'user' | 'assistant'} MessageRole
 * @typedef {'streaming' | 'completed' | 'failed' | 'cancelled'} MessageStatus
 * @typedef {{ id: string, role: MessageRole, content: string, createdAt: string, status: MessageStatus }} ChatMessage
 * @typedef {{ id: string, title: string, messages: ChatMessage[], createdAt: string, updatedAt: string }} Conversation
 * @typedef {{ role: MessageRole, content: string }} ChatRequestMessage
 *
 * Runtime model factory for new messages. The typedefs above keep the model
 * documented while the application itself stays plain JavaScript.
 */
export function createMessage(role, content, status = 'completed') {
  return { id: crypto.randomUUID(), role, content, createdAt: new Date().toISOString(), status }
}
