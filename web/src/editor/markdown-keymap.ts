import { type ChangeSpec, EditorSelection, type StateCommand } from '@codemirror/state'
import type { Command, KeyBinding } from '@codemirror/view'
import { isBlockWidget } from './decorations'
import { startNextLine, startNextParagraph } from './line-breaks'
import { getEditorSyntaxRanges } from './page-state'

function createToggleMark(mark: string): StateCommand {
  return ({ state, dispatch }) => {
    const change = state.changeByRange(({ from, to }) => {
      const textBefore = state.sliceDoc(from - mark.length, from)
      const textAfter = state.sliceDoc(to, to + mark.length)
      const isMarked = textBefore === mark && textAfter === mark
      if (isMarked) {
        const removeMarks: ChangeSpec = [
          { from: from - mark.length, to: from },
          { from: to, to: to + mark.length },
        ]
        return { changes: removeMarks, range: EditorSelection.range(from - mark.length, to - mark.length) }
      }

      const addMarks: ChangeSpec = [
        { from, insert: mark },
        { from: to, insert: mark },
      ]
      return { changes: addMarks, range: EditorSelection.range(from + mark.length, to + mark.length) }
    })
    dispatch(state.update(change, { userEvent: 'input' }))
    return true
  }
}

/** Opens a table, block or drawing when the cursor moves onto it. CodeMirror would skip it. */
function createMoveIntoWidget(direction: 'up' | 'down'): Command {
  return (view) => {
    const { state } = view
    const cursor = state.selection.main
    if (!cursor.empty) return false

    // All lines of a paragraph, which show as one text.
    const line = view.lineBlockAt(cursor.head)
    const nextNumber = direction === 'down' ? state.doc.lineAt(line.to).number + 1 : state.doc.lineAt(line.from).number - 1
    if (nextNumber < 1 || nextNumber > state.doc.lines) return false

    // In a long, wrapped line the cursor may still move inside of it.
    const moved = view.moveVertically(cursor, direction === 'down')
    const staysInLine = moved.head >= line.from && moved.head <= line.to && moved.head !== cursor.head
    if (staysInLine) return false

    const nextLine = state.doc.line(nextNumber)
    const isWidgetNext = getEditorSyntaxRanges(state).some((range) => {
      const isOpen = range.from <= line.to && range.to >= line.from
      return isBlockWidget(range) && !isOpen && range.from <= nextLine.to && range.to >= nextLine.from
    })
    if (!isWidgetNext) return false

    view.dispatch({ selection: { anchor: nextLine.from }, scrollIntoView: true, userEvent: 'select' })
    return true
  }
}

/** Keeps the # of the title when Backspace clears it. */
const keepTitleMark: Command = ({ state }) => {
  const mark = '# '
  const cursor = state.selection.main
  return cursor.empty && cursor.head === mark.length && state.sliceDoc(0, mark.length) === mark
}

export const markdownKeymap: KeyBinding[] = [
  { key: 'Backspace', run: keepTitleMark },
  { key: 'Enter', run: startNextParagraph, shift: startNextLine },
  { key: 'Mod-b', run: createToggleMark('**') },
  { key: 'Mod-i', run: createToggleMark('*') },
  { key: 'Mod-e', run: createToggleMark('`') },
  { key: 'ArrowDown', run: createMoveIntoWidget('down') },
  { key: 'ArrowUp', run: createMoveIntoWidget('up') },
]
