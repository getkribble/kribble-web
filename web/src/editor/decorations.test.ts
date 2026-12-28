import { EditorState } from '@codemirror/state'
import { expect, test } from 'vitest'
import { getSyntaxRanges, parsePage } from '../engine'
import { createDecorations } from './decorations'
import { TextWidget } from './widgets'

interface DecorationSpec {
  /** For decorations that only style their text. */
  class?: string
  widget?: object
}

/**
 * The visible text, with <Name> for each widget and <class> for a widget that is only text.
 * A null cursor is an editor without the focus.
 */
function getVisibleText(text: string, cursor: number | null) {
  const state = EditorState.create({ doc: text, selection: { anchor: cursor ?? 0 } })
  const { decorations } = createDecorations(state, getSyntaxRanges(parsePage(text)), {
    isFocused: cursor !== null,
    location: { path: 'a.md', pagesAddress: '#', filesAddress: '/f/' },
  })

  const replacements: { from: number; to: number; widget?: object }[] = []
  decorations.between(0, text.length, (from, to, decoration) => {
    const spec = decoration.spec as DecorationSpec
    if (!spec.class) replacements.push({ from, to, widget: spec.widget })
  })
  // The editor may return nested ones last.
  replacements.sort((a, b) => a.from - b.from || b.to - a.to)

  let visibleText = ''
  let position = 0
  for (const { from, to, widget } of replacements) {
    if (from < position) continue
    visibleText += text.slice(position, from)
    if (widget) visibleText += `<${widget instanceof TextWidget ? widget.className : widget.constructor.name}>`
    position = to
  }
  return visibleText + text.slice(position)
}

test('markup is hidden, except on the line with the cursor', () => {
  const text = '# Title\n\nSome **bold** and [a link](b.md).'
  expect(getVisibleText(text, null)).toBe('Title\n\nSome bold and a link.')
  expect(getVisibleText(text, 2)).toBe('# Title\n\nSome bold and a link.')
  expect(getVisibleText(text, 12)).toBe('Title\n\nSome **bold** and [a link](b.md).')
})

test('lists, tasks, callouts and dividers', () => {
  const text = '- a\n- [x] b\n1. c\n\n> [!TIP]\n> d\n\n---\n'
  expect(getVisibleText(text, null)).toBe(
    '<cm-bullet> a\n<CheckboxWidget> b\n1. c\n\n<cm-callout-title>\nd\n\n<cm-divider>\n',
  )
})

test('a paragraph on several lines is one text, also with the cursor in it', () => {
  const text = 'a **b\nc** `d\ne`\n\n- f\n  g\n\n> [!TIP]\n> h\n> i\n\nj\\\nk'
  expect(getVisibleText(text, null)).toBe(
    'a b<cm-character>c d<cm-character>e\n\n<cm-bullet> f<cm-character>g\n\n'
    + '<cm-callout-title>\nh<cm-character>i\n\nj\nk',
  )
  expect(getVisibleText(text, 0)).toContain('a **b<cm-character>c** `d<cm-character>e`\n\n<cm-bullet> f')
})

test('a block is drawn until the cursor is in it, and then it is lines of text', () => {
  const text = ':::tabs\n### A\none\n\n### B\ntwo\n:::\n\n:::details More\nthree\n:::'
  expect(getVisibleText(text, null)).toBe('<RenderedWidget>\n\n<RenderedWidget>')
  expect(getVisibleText(text, 0)).toBe(':::tabs\nA\none\n\nB\ntwo\n\n\n<RenderedWidget>')
  expect(getVisibleText(text, text.indexOf('B'))).toBe('tabs\nA\none\n\n### B\ntwo\n\n\n<RenderedWidget>')
})

test('blocks in a block are drawn on their own', () => {
  const text = ':::steps\n### A\n:::cards\n- [B](b.md)\n:::\n|c|\n|-|\n:::'
  expect(getVisibleText(text, 0)).toBe(':::steps\nA\n<RenderedWidget>\n<RenderedWidget>\n')
})

test('a block that is not finished or not known stays text', () => {
  expect(getVisibleText('x\n:::tabs\n### A\ny', 0)).toBe('x\ntabs\nA\ny')
  expect(getVisibleText('x\n:::magic\ny\n:::', 0)).toBe('x\nmagic\ny\n')
})

test('a drawing shows its text and its picture together', () => {
  const text = 'x\n```diagram\nA -> B\n```\ny'
  expect(getVisibleText(text, 0)).toBe('x\n<RenderedWidget>\ny')
  expect(getVisibleText(text, 15)).toBe('x\n<cm-label><FullScreenWidget>\nA -> B\n<cm-label><RenderedWidget>\ny')
  // The cursor reveals its line.
  expect(getVisibleText(text, 4)).toBe('x\n```diagram<FullScreenWidget>\nA -> B\n<cm-label><RenderedWidget>\ny')
})

test('drawn tables and settings show their text when the cursor is in them', () => {
  const text = '---\nname: A\n---\n|a|\n|-|\n|**b**|\n'
  expect(getVisibleText(text, null)).toBe('<SettingsWidget>\n<RenderedWidget>\n')
  expect(getVisibleText(text, 18)).toBe('<SettingsWidget>\n|a|\n|-|\n|b|\n')
  expect(getVisibleText(text, text.indexOf('b'))).toBe('<SettingsWidget>\n|a|\n|-|\n|**b**|\n')
})
