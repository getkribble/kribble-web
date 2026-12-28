// The keyboard of a phone covers the page, because browsers don't make the page shorter for it.
import { onScopeDispose, ref } from 'vue'

/** Smaller values are the browser's own bar. */
const MIN_KEYBOARD_HEIGHT = 100

/** The height of the window that the keyboard covers, in pixels. */
export function useKeyboardHeight() {
  const keyboardHeight = ref(0)
  const { visualViewport } = window
  if (!visualViewport) return keyboardHeight

  function measure() {
    const visibleBottom = visualViewport!.offsetTop + visualViewport!.height * visualViewport!.scale
    const coveredHeight = document.documentElement.clientHeight - visibleBottom
    keyboardHeight.value = coveredHeight > MIN_KEYBOARD_HEIGHT ? coveredHeight : 0
  }

  measure()
  visualViewport.addEventListener('resize', measure)
  visualViewport.addEventListener('scroll', measure)
  onScopeDispose(() => {
    visualViewport.removeEventListener('resize', measure)
    visualViewport.removeEventListener('scroll', measure)
  })
  return keyboardHeight
}
