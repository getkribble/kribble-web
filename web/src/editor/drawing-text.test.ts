import { EditorState } from '@codemirror/state'
import { expect, test } from 'vitest'
import { readDrawing, toPageText } from './drawing-text'
import { pageStateExtension } from './page-state'

/** Changes the first drawing in a page like the dialog does. */
function changeDrawing(page: string, text: string) {
  const state = EditorState.create({ doc: page, extensions: [pageStateExtension] })
  const drawing = readDrawing(state, page.indexOf('```'))!
  const changes = { from: drawing.from, to: drawing.to, insert: toPageText(drawing, text) }
  return { oldText: drawing.text, page: state.update({ changes }).state.doc.toString() }
}

test.each([
  ['x\n```diagram sequence\nA -> B\n\nB\n```\ny', 'A -> B\n\nB', 'x\n```diagram sequence\nC\n\nD\n```\ny'],
  ['```chart\n```', '', '```chart\nC\n\nD\n```'],
  ['```chart\nbar', 'bar', '```chart\nC\n\nD'],
  ['> ```diagram\n> A:\n>   B\n> ```', 'A:\n  B', '> ```diagram\n> C\n>\n> D\n> ```'],
  ['- ```diagram\n  A\n  ```', 'A', '- ```diagram\n  C\n\n  D\n  ```'],
])('the drawing in %j', (page, oldText, newPage) => {
  expect(changeDrawing(page, 'C\n\nD')).toEqual({ oldText, page: newPage })
})
