import { expect, test } from 'vitest'
import { getColumn } from './page-place'

test('finds the clicked spot in a line with markup', () => {
  const getRest = (line: string, textBefore: string) => line.slice(getColumn(line, textBefore))
  expect(getRest('plain text', 'plain ')).toBe('text')
  expect(getRest('- **Bold** and more', 'Bold an')).toBe('d more')
  expect(getRest('See [the page](a.md) now', 'See the page n')).toBe('ow')
  expect(getRest('| a | b |', 'ab')).toBe(' |')
  expect(getRest('Árvíz 😀 x', 'Árvíz 😀')).toBe(' x')
  expect(getRest('text', '')).toBe('text')
})
