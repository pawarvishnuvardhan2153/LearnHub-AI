import { useChatStore } from '@/stores/chatStore'

export function useChatStream() {
  const chat = useChatStore()
  return { send: chat.sendMessage, stop: chat.cancelGeneration }
}
