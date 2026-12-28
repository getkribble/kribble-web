import { CompletionContext } from '@codemirror/autocomplete'
import { EditorState } from '@codemirror/state'
import { expect, test } from 'vitest'
import { createLinkCompletion } from './link-completion'

const completeLink = createLinkCompletion(() => [{ relativePath: 'My page.md', title: 'My page' }])

function complete(text: string) {
  const state = EditorState.create({ doc: text })
  const result = completeLink(new CompletionContext(state, text.length, false))
  return result && text.slice(0, result.from) + result.options[0]!.label
}

test('an address with spaces gets one pair of angle brackets', () => {
  expect(complete('[a](My')).toBe('[a](<My page.md>')
  expect(complete('[a](<My')).toBe('[a](<My page.md')
})

test('there are no suggestions outside of a link', () => {
  expect(complete('My')).toBeNull()
})
