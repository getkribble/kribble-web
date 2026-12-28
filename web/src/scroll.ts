// Scroll positions by history entry. The browser can't restore them, because pages load after their
// address changed.
import { nextTick } from 'vue'
import type { RouteLocationNormalized } from 'vue-router'

interface ScrollPosition {
  left: number
  top: number
}

addEventListener('pagehide', saveScrollPosition) // before a reload

/** Has to run before the address changes. */
export function saveScrollPosition() {
  const scroll: ScrollPosition = { left: scrollX, top: scrollY }
  history.replaceState({ ...history.state, scroll }, '')
}

/** True while leaving a screen with Back or Forward. The browser's history is already at the other one. */
export function isLeavingThroughHistory(from: RouteLocationNormalized) {
  return history.state?.current !== from.fullPath
}

/** Restores the position after Back or a reload. Otherwise scrolls to the top. */
export async function restoreScrollPosition() {
  await nextTick()
  const saved = (history.state as { scroll?: ScrollPosition } | null)?.scroll
  if (saved) {
    scrollTo(saved.left, saved.top)
  } else if (!location.hash) {
    // RenderedPage scrolls to the heading of a hash.
    scrollTo(0, 0)
  }
}
