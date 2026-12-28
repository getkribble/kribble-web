// Maps positions in the engine's HTML to positions in the text and back, to keep the scroll position when
// the editor opens or closes. The engine marks elements with their first line in the text: data-line="12".

export interface PagePlace {
  /** Counted from 1. */
  line: number
  /** The visible text before the clicked position on its line, without markup. */
  textBefore: string
  /** The distance from the top of the window. */
  top: number
}

const LINE_MARK = '[data-line]'

/** The clicked position in the text, or null when it is unknown. */
export function findClickedPlace(event: MouseEvent): PagePlace | null {
  const element = (event.target as Element).closest<HTMLElement>(LINE_MARK)
  if (!element) return null

  const start: PagePlace = { line: getLine(element), textBefore: '', top: element.getBoundingClientRect().top }
  const caret = getCaretAt(event.clientX, event.clientY)
  const isPicture = element.tagName === 'FIGURE'
  if (!caret || isPicture || !element.contains(caret.startContainer)) return start

  const before = document.createRange()
  before.setStart(element, 0)
  before.setEnd(caret.startContainer, caret.startOffset)
  // The HTML has line breaks only where the text has them.
  const linesBefore = before.toString().split('\n')
  return {
    line: start.line + linesBefore.length - 1,
    textBefore: linesBefore.at(-1)!,
    top: caret.getClientRects()[0]?.top ?? start.top,
  }
}

function getCaretAt(x: number, y: number) {
  const isOldSafari = typeof document.caretPositionFromPoint !== 'function'
  if (isOldSafari) return document.caretRangeFromPoint(x, y)

  const position = document.caretPositionFromPoint(x, y)
  if (!position) return null
  const caret = document.createRange()
  caret.setStart(position.offsetNode, position.offset)
  return caret
}

/** The column of a place in a line of the text. Skips markup that isn't in `textBefore`. */
export function getColumn(lineText: string, textBefore: string) {
  let column = 0
  for (const character of textBefore) {
    const index = lineText.indexOf(character, column)
    if (index >= 0) column = index + character.length
  }
  return column
}

/** The first element that starts below `top`, or else the one at `top`, such as a long table. */
export function findPlaceBelow(page: Element, top: number): PagePlace | null {
  const elements = [...page.querySelectorAll<HTMLElement>(`:scope > ${LINE_MARK}`)]
  const isOnScreen = (element: HTMLElement) => {
    const elementTop = element.getBoundingClientRect().top
    return elementTop >= top && elementTop < innerHeight
  }
  const element = elements.find(isOnScreen) ?? elements.findLast((e) => e.getBoundingClientRect().top < top)
  if (!element) return null
  return { line: getLine(element), textBefore: '', top: element.getBoundingClientRect().top }
}

/** The line of the text at a height of the window. 0 above the first one. */
export function getLineAt(page: Element, top: number) {
  const elements = [...page.querySelectorAll<HTMLElement>(`:scope > ${LINE_MARK}`)]
  const element = elements.findLast((e) => e.getBoundingClientRect().top <= top)
  return element ? getLine(element) : 0
}

export function scrollToPlace(page: Element, place: PagePlace) {
  const elements = [...page.querySelectorAll<HTMLElement>(LINE_MARK)]
  const element = elements.findLast((e) => getLine(e) <= place.line && isVisible(e))
  if (element) scrollBy(0, element.getBoundingClientRect().top - place.top)
}

function getLine(element: HTMLElement) {
  return Number(element.dataset.line)
}

/** False in a closed tab. */
function isVisible(element: HTMLElement) {
  return element.getClientRects().length > 0
}
