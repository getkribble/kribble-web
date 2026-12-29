import { expect, test } from 'vitest'
import type { Space } from '../api'
import { findFolders, findSpaces, findTypedSpace, getFolders, splitQuery } from './places'

const plugins = { slug: 'plugins', name: 'Aurora Plugins' } as Space
const docs = { slug: 'docs', name: 'Docs' } as Space
const spaces = [plugins, docs]

test('the place is everything after in:', () => {
  expect(splitQuery('in:Aurora Plugins/Crafting')).toEqual({ words: '', place: 'Aurora Plugins/Crafting' })
  expect(splitQuery('recipe book in: docs')).toEqual({ words: 'recipe book', place: 'docs' })
  expect(splitQuery('IN:')).toEqual({ words: '', place: '' })
  expect(splitQuery('margin:4px')).toBeNull()
  expect(splitQuery('recipe')).toBeNull()
})

test('spaces are found by a part of their name', () => {
  expect(findSpaces('plug', spaces)).toEqual([{ space: 'plugins', spaceName: 'Aurora Plugins', folder: '' }])
  expect(findSpaces('', spaces)).toHaveLength(2)
})

test('folders are found after the name of the space and a slash', () => {
  expect(findTypedSpace('aurora plugins', spaces)).toBeUndefined()
  expect(findTypedSpace('aurora plugins/cra', spaces)).toBe(plugins)

  const folders = getFolders([{ path: 'Crafting/recipes/a.md' }, { path: 'Crafting/b.md' }, { path: 'c.md' }])
  expect(folders).toEqual(['Crafting', 'Crafting/recipes'])
  const found = findFolders('aurora plugins/REC', plugins, folders)
  expect(found).toEqual([{ space: 'plugins', spaceName: 'Aurora Plugins', folder: 'Crafting/recipes' }])
})
