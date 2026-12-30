import { shallowRef } from 'vue'
import { isNarrowScreen, isSidebarOpen } from './sidebar-state'

/** Phones use swipes from the edges of the screen for Back and Forward. */
const SCREEN_EDGE = 24
/** A shorter movement can still become a tap. */
const MIN_DISTANCE = 8
/** After a longer press, the phone selects text or drags an entry of the sidebar. */
const MAX_PRESS_MS = 300
/** The width of the movement divided by its height. Below this, it scrolls the page. */
const MIN_SIDEWAYS_RATIO = 1.5
/** In pixels per millisecond. A faster swipe opens or closes the sidebar at any length. */
const FAST_SPEED = 0.3
/** A finger that rests this long before it is lifted has no speed. */
const MAX_REST_MS = 100

interface TouchPoint {
  x: number
  y: number
  time: number
}

/** Opens and closes the sidebar of a narrow screen with a swipe that starts anywhere on the page. */
export function useSidebarSwipe() {
  /** The visible part of the sidebar during a swipe, from 0 to 1. Null at other times. */
  const visiblePart = shallowRef<number | null>(null)
  /** Null when the current touch can't become a swipe. */
  let start: TouchPoint | null = null
  let last: TouchPoint = { x: 0, y: 0, time: 0 }
  let speed = 0

  function onTouchStart(event: TouchEvent) {
    if (visiblePart.value !== null) return // a second finger
    const point = getPoint(event)
    const isAtEdge = point.x < SCREEN_EDGE || point.x > innerWidth - SCREEN_EDGE
    start = isNarrowScreen() && !isAtEdge && event.touches.length === 1 ? point : null
    last = point
    speed = 0
  }

  function onTouchMove(event: TouchEvent) {
    if (!start) return
    const point = getPoint(event)
    if (visiblePart.value === null) {
      if (Math.hypot(point.x - start.x, point.y - start.y) < MIN_DISTANCE) return
      if (!event.cancelable || !isSidebarSwipe(start, point, event.target as Element)) {
        start = null
        return
      }
      visiblePart.value = isSidebarOpen.value ? 1 : 0
      isSidebarOpen.value = true
      last = point
    }

    event.preventDefault() // the page doesn't scroll
    const part = visiblePart.value + (point.x - last.x) / getSidebarWidth()
    visiblePart.value = Math.max(0, Math.min(part, 1))
    if (point.time > last.time) speed = (point.x - last.x) / (point.time - last.time)
    last = point
  }

  function onTouchEnd(event: TouchEvent) {
    start = null
    if (visiblePart.value === null) return
    const isFast = Math.abs(speed) > FAST_SPEED && event.timeStamp - last.time < MAX_REST_MS
    isSidebarOpen.value = isFast ? speed > 0 : visiblePart.value > 0.5
    visiblePart.value = null
  }

  return { visiblePart, onTouchStart, onTouchMove, onTouchEnd }
}

function getPoint(event: TouchEvent): TouchPoint {
  const { clientX, clientY } = event.touches[0]!
  return { x: clientX, y: clientY, time: event.timeStamp }
}

/** The same width is in the styles of AppLayout. */
function getSidebarWidth() {
  return Math.min(innerWidth * 0.86, 340)
}

function isSidebarSwipe(start: TouchPoint, point: TouchPoint, target: Element) {
  const width = point.x - start.x
  const height = Math.abs(point.y - start.y)
  const isSideways = Math.abs(width) > height * MIN_SIDEWAYS_RATIO
  const isLongPress = point.time - start.time > MAX_PRESS_MS
  if (!isSideways || isLongPress) return false
  if (isSidebarOpen.value) return width < 0
  return width > 0 && !target.closest('.editor, input, textarea') && !isInsidePanelOrScrolled(target)
}

/** For panels above the page, and for wide tables and code that can still scroll back. */
function isInsidePanelOrScrolled(target: Element) {
  for (let element: Element | null = target; element; element = element.parentElement) {
    if (element.scrollLeft > 0 || getComputedStyle(element).position === 'fixed') return true
  }
  return false
}
