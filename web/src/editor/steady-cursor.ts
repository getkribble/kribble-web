// Keeps the clicked line at its place on the screen while blocks above it open and close, which changes their height.

import type { Transaction } from '@codemirror/state'
import { EditorView } from '@codemirror/view'

interface Place {
  position: number
  top: number
}

/** For the editor's dispatchTransactions. */
export function updateSteadily(transactions: readonly Transaction[], view: EditorView) {
  const place = findCursorPlace(transactions, view)
  view.update(transactions)
  if (!place) return

  view.coordsAtPos(place.position) // makes the editor finish its own scrolling
  const newTop = getElementAt(view, place.position).getBoundingClientRect().top
  if (Math.abs(newTop - place.top) < 1) return
  scrollBy(0, newTop - place.top)

  // This could have undone the editor's scrolling.
  const mustShowCursor = transactions.some((transaction) => transaction.scrollIntoView)
  if (mustShowCursor) view.dispatch({ effects: EditorView.scrollIntoView(view.state.selection.main.head) })
}

/** The target of the cursor, before it opens. Undefined when the text changes, or when it is off the screen. */
function findCursorPlace(transactions: readonly Transaction[], view: EditorView): Place | undefined {
  const last = transactions.at(-1)
  const isOnlyMove = last?.selection !== undefined && transactions.every((transaction) => !transaction.docChanged)
  if (!isOnlyMove) return undefined

  const position = view.lineBlockAt(last.newSelection.main.head).from
  const isDrawn = position >= view.viewport.from && position <= view.viewport.to // lines far off the screen aren't
  if (!isDrawn) return undefined

  const { top, bottom } = getElementAt(view, position).getBoundingClientRect()
  const isOnScreen = bottom > 0 && top < innerHeight
  return isOnScreen ? { position, top } : undefined
}

/** `position` is the start of a line or block. */
function getElementAt(view: EditorView, position: number) {
  const { node, offset } = view.domAtPos(position, 1)
  let element = node === view.contentDOM ? node.childNodes[offset]! : node
  while (element.parentNode !== view.contentDOM) element = element.parentNode!
  return element as HTMLElement
}
