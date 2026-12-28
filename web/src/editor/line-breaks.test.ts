import { EditorState, type StateCommand } from '@codemirror/state'
import { expect, test } from 'vitest'
import { keepParagraphsApart, startNextLine, startNextParagraph } from './line-breaks'
import { pageStateExtension } from './page-state'

const CURSOR = '^'

function createState(text: string) {
  const cursor = text.indexOf(CURSOR)
  return EditorState.create({
    doc: text.replace(CURSOR, ''),
    selection: { anchor: cursor },
    extensions: [pageStateExtension, keepParagraphsApart],
  })
}

function show(state: EditorState) {
  const cursor = state.selection.main.head
  return state.sliceDoc(0, cursor) + CURSOR + state.sliceDoc(cursor)
}

/** Returns undefined when the command leaves the key to the editor. */
function run(command: StateCommand, text: string) {
  let state = createState(text)
  const isHandled = command({ state, dispatch: (transaction) => (state = transaction.state) })
  return isHandled ? show(state) : undefined
}

test.each([
  ['a^', 'a\n\n^'],
  ['a^ b', 'a\n\n^b'],
  ['a^\nb', 'a\n\n^b'],
  ['^a', '\n\n^a'],
  ['- a^', '- a\n- ^'],
  ['- a\n  b^', '- a\n  b\n- ^'],
  ['9. [x] a^b', '9. [x] a\n10. [ ] ^b'],
  ['- a\n\n  b^', '- a\n\n  b\n\n  ^'],
  ['> a^', '> a\n>\n> ^'],
  ['> [!TIP]^', '> [!TIP]\n> ^'],
  ['> - a^', '> - a\n> - ^'],
  // An empty item or quote ends, and the next text isn't a part of it.
  ['- a\n- ^', '- a\n\n^'],
  ['> a\n>\n> ^', '> a\n\n^'],
  ['> [!TIP]\n> ^', '> [!TIP]\n\n^'],
  ['> > a\n> >\n> > ^', '> > a\n>\n> ^'],
  ['- a\n  - ^', '- a\n\n  ^'],
])('Enter in %j', (text, expected) => {
  expect(run(startNextParagraph, text)).toBe(expected)
})

test.each(['# a^', '', '^\n\na', '```\na^\n```', '|a|^', '|a|\n|-|^', ':::tabs^'])('Enter in %j is only a line break', (text) => {
  expect(run(startNextParagraph, text || CURSOR)).toBeUndefined()
})

test.each([
  ['a^b', 'a\\\n^b'],
  ['- a^', '- a\\\n  ^'],
  ['> 1. a^', '> 1. a\\\n>    ^'],
  ['# a^', undefined],
])('Shift+Enter in %j', (text, expected) => {
  expect(run(startNextLine, text)).toBe(expected)
})

test.each([
  ['a\n^\nb', 'a\n\nx^\n\nb'],
  ['a\n^', 'a\n\nx^'],
  ['a\n\n^', 'a\n\nx^'],
  ['- a\n^', '- a\n\nx^'],
  ['a\\\n^', 'a\\\nx^'],
  ['# a\n^', '# a\nx^'],
  ['```\na\n^\n```', '```\na\nx^\n```'],
  ['|a|\n^', '|a|\nx^'],
])('typing in %j', (text, expected) => {
  const state = createState(text)
  const typed = state.update(state.replaceSelection('x'), { userEvent: 'input.type' })
  expect(show(typed.state)).toBe(expected)
})
