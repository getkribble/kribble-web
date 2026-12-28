// Enter in text, by the rules of markdown: a paragraph ends at an empty line, and a line break alone is a space.

import { EditorState, type StateCommand, type TransactionSpec } from '@codemirror/state'
import { getEditorSyntaxRanges, isCursorInCode } from './page-state'

/** The prefix of a line: quote marks, then a list marker, then a checkbox. */
const LINE_PREFIX = /^(?<quote>\s*(?:> ?)*)(?<marker>(?:[-*+]|(?<number>\d+)(?<delimiter>[.)])) +)?(?<checkbox>\[[ xX]\] +)?/
/** At the end of a line, a line break on the page too. */
const HARD_BREAK = '\\'

/** Starts the next list item, or else the next paragraph. In an empty item or quote it ends that. */
export const startNextParagraph: StateCommand = ({ state, dispatch }) => {
  const cursor = state.selection.main.from
  const line = state.doc.lineAt(cursor)
  const paragraph = findRange(state, 'paragraph', cursor)
  const { prefix, quote, marker, number, delimiter, checkbox } = readPrefix(state, paragraph?.from ?? cursor)
  const isAfterPrefix = paragraph || (prefix.trim() !== '' && cursor >= line.from + prefix.length)
  if (!isAfterPrefix || state.selection.ranges.length > 1 || isCursorInCode(state)) return false

  const isEmptyLine = line.text === prefix
  if (isEmptyLine) {
    // The list ends first, and the innermost quote on the next Enter.
    const outerPrefix = marker ? quote : quote.replace(/> ?$/, '')
    const lineBefore = line.number > 1 ? state.doc.line(line.number - 1) : line
    const isAfterEmptyLine = lineBefore.text.trimEnd() === quote.trimEnd()
    const from = isAfterEmptyLine ? lineBefore.from : line.from
    return replace(from, line.to, `${outerPrefix.trimEnd()}\n${outerPrefix}`)
  }

  if (marker) {
    const nextMarker = number ? `${Number(number) + 1}${delimiter} ` : marker
    return breakLine(`\n${quote}${nextMarker}${checkbox ? '[ ] ' : ''}`)
  }
  return breakLine(paragraph ? `\n${quote.trimEnd()}\n${quote}` : `\n${quote}`)

  /** Removes the spaces at the cursor, which would start the new line. */
  function breakLine(text: string) {
    const { from, to } = state.selection.main
    const wrap = from === to ? findRange(state, 'line-wrap', from) : undefined
    const spaces = /^ */.exec(state.sliceDoc(to, state.doc.lineAt(to).to))![0]
    return replace(wrap?.from ?? from, wrap?.to ?? to + spaces.length, text)
  }

  function replace(from: number, to: number, insert: string) {
    dispatch(state.update({
      changes: { from, to, insert },
      selection: { anchor: from + insert.length },
      scrollIntoView: true,
      userEvent: 'input',
    }))
    return true
  }
}

export const startNextLine: StateCommand = ({ state, dispatch }) => {
  const paragraph = findRange(state, 'paragraph', state.selection.main.from)
  if (!paragraph) return false

  const { quote, marker } = readPrefix(state, paragraph.from)
  const lineBreak = `${HARD_BREAK}\n${quote}${' '.repeat(marker.length)}`
  dispatch(state.update(state.replaceSelection(lineBreak), { scrollIntoView: true, userEvent: 'input' }))
  return true
}

/** Text that is typed on an empty line next to a paragraph would join it. This keeps them apart. */
export const keepParagraphsApart = EditorState.transactionFilter.of((transaction) => {
  const { startState, changes } = transaction
  const { doc, selection } = startState
  const line = doc.lineAt(selection.main.from)
  if (!transaction.isUserEvent('input.type') || line.length > 0 || isCursorInCode(startState)) return transaction

  const typedLength = changes.newLength - changes.length
  const typedText = transaction.newDoc.sliceString(line.from, line.from + typedLength)
  if (typedText.trim() === '') return transaction

  const specs: TransactionSpec[] = [transaction]
  const isBeforeParagraph = line.number < doc.lines && findRange(startState, 'paragraph', line.to + 1)
  if (isBeforeParagraph) specs.push({ changes: { from: line.from + typedLength, insert: '\n' }, sequential: true })
  const isAfterParagraph = line.number > 1 && findRange(startState, 'paragraph', line.from - 1)
  const isAfterHardBreak = doc.sliceString(0, line.from).endsWith(`${HARD_BREAK}\n`)
  if (isAfterParagraph && !isAfterHardBreak) specs.push({ changes: { from: line.from, insert: '\n' }, sequential: true })
  return specs
})

function findRange(state: EditorState, kind: 'paragraph' | 'line-wrap', position: number) {
  return getEditorSyntaxRanges(state).find((range) => range.kind === kind && range.from <= position && position <= range.to)
}

function readPrefix(state: EditorState, position: number) {
  const match = LINE_PREFIX.exec(state.doc.lineAt(position).text)!
  const { quote = '', marker = '', number, delimiter, checkbox } = match.groups!
  return { prefix: match[0], quote, marker, number, delimiter, checkbox }
}
