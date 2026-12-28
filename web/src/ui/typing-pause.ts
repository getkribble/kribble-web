import { onScopeDispose, ref, watch } from 'vue'

/** Long enough not to end between two keys. */
export const TYPING_PAUSE_MS = 300

/** Follows a text only when typing pauses, for what doesn't have to change with every key. */
export function useSettledText(getText: () => string) {
  const settledText = ref(getText())
  let timer: ReturnType<typeof setTimeout> | undefined

  watch(getText, (newText) => {
    clearTimeout(timer)
    timer = setTimeout(() => (settledText.value = newText), TYPING_PAUSE_MS)
  })
  onScopeDispose(() => clearTimeout(timer))

  return settledText
}
