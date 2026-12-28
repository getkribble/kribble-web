import { ref } from 'vue'
import { getErrorMessage } from '../errors'

export interface Message {
  id: number
  text: string
  isError: boolean
}

const MESSAGE_DURATION_MS = 3000
const ERROR_DURATION_MS = 7000

export const messages = ref<Message[]>([])

let lastId = 0

export function showMessage(text: string) {
  addMessage({ id: ++lastId, text, isError: false }, MESSAGE_DURATION_MS)
}

export function showError(error: unknown) {
  addMessage({ id: ++lastId, text: getErrorMessage(error), isError: true }, ERROR_DURATION_MS)
}

function addMessage(message: Message, durationMs: number) {
  messages.value.push(message)
  setTimeout(() => {
    messages.value = messages.value.filter((other) => other.id !== message.id)
  }, durationMs)
}
