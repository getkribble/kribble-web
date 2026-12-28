import { expect, test } from 'vitest'
import { getRelativePath, toFileName } from './paths'

test('relative paths', () => {
  expect(getRelativePath('a/b/c.md', 'a/d.md')).toBe('../d.md')
  expect(getRelativePath('a.md', 'b/c.md')).toBe('b/c.md')
  expect(getRelativePath('a/b.md', 'a/_assets/p.png')).toBe('_assets/p.png')
  expect(getRelativePath('a/b.md', 'a')).toBe('../a')
})

test('file names from titles', () => {
  expect(toFileName('What? Is: this / 100%')).toBe('What Is this 100')
  expect(toFileName('...')).toBe('Untitled')
})
