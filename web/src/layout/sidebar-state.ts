// On a wide screen the sidebar stays as the user left it. On a narrow one it covers the page, and
// starts closed.
import { ref } from 'vue'

const STORAGE_KEY = 'sidebar'
/** The same width is in the styles of the components. */
const MAX_NARROW_WIDTH = 820

export function isNarrowScreen() {
  return innerWidth <= MAX_NARROW_WIDTH
}

export const isSidebarOpen = ref(!isNarrowScreen() && localStorage.getItem(STORAGE_KEY) !== 'closed')

export function toggleSidebar() {
  isSidebarOpen.value = !isSidebarOpen.value
  if (!isNarrowScreen()) localStorage.setItem(STORAGE_KEY, isSidebarOpen.value ? 'open' : 'closed')
}
