import type { EditorState } from '@codemirror/state'
import { getEditorSyntaxRanges } from './page-state'
import { FENCE_LINE } from './widgets'

export interface DrawingText {
  /** "diagram" or "chart". */
  language: string
  /** Such as ```diagram sequence. */
  openingFence: string
  /** The lines between the fences. */
  text: string
  /** The range of those lines, with the line breaks before and after them. */
  from: number
  to: number
  /** The prefix of each line in a quote or a list. */
  linePrefix: string
  isClosed: boolean
}

export function readDrawing(state: EditorState, position: number): DrawingText | undefined {
  const range = getEditorSyntaxRanges(state).find(({ kind, from, to }) =>
    kind === 'drawing' && from <= position && position <= to)
  if (!range) return undefined

  const { doc } = state
  const firstLine = doc.lineAt(range.from)
  const lastLine = doc.lineAt(range.to)
  const isClosed = lastLine.number > firstLine.number && FENCE_LINE.test(lastLine.text)
  // The first line can have a list marker where the others have spaces.
  const linePrefix = /^[^`~]*/.exec(firstLine.text)![0].replace(/[^\s>]/g, ' ')
  const from = firstLine.to
  const to = isClosed ? lastLine.from : range.to
  const lines = doc.sliceString(from, to).split('\n').slice(1, isClosed ? -1 : undefined)
  const withoutPrefix = (line: string) =>
    line.startsWith(linePrefix) ? line.slice(linePrefix.length) : line.replace(/^[ >]+/, '')
  const text = lines.map(withoutPrefix).join('\n')
  const openingFence = firstLine.text.slice(linePrefix.length)
  return { language: range.name!, openingFence, text, from, to, linePrefix, isClosed }
}

/** The replacement for the page's text between `from` and `to`. */
export function toPageText({ linePrefix, isClosed }: DrawingText, text: string) {
  const lines = text.split('\n').map((line) => (linePrefix + line).trimEnd())
  return `\n${lines.join('\n')}${isClosed ? '\n' : ''}`
}
