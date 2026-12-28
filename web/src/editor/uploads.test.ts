import { expect, test } from 'vitest'
import { getUploadName } from './uploads'

test('names of uploads fit into paths and links on every computer', () => {
  const now = new Date('2026-01-02T03:04:05Z')
  function getName(name: string) {
    return getUploadName({ name }, now)
  }
  expect(getName('Árak (2026) #1.xlsx')).toBe('Árak-2026-1.xlsx')
  expect(getName('../a/b.png')).toBe('a-b.png')
  expect(getName('image.png')).toBe('picture-2026-01-02-03-04-05.png')
  expect(getName('...')).toBe('picture-2026-01-02-03-04-05.png')
})
