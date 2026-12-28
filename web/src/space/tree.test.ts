import { expect, test } from 'vitest'
import type { NoteSummary } from '../api'
import { buildTree, findPageEntry, getNewOrders, type TreeEntry } from './tree'

function createNote(path: string, title: string, order: number | null = null): NoteSummary {
  return { path, title, description: '', order, version: 1, updatedAt: '', hasOnlyTitle: false }
}

/** Pages as their titles, and folders as [title, page, content]. */
function getOutline(folder: TreeEntry): unknown[] {
  return folder.children.map((entry) => {
    if (!entry.isFolder) return entry.title
    return [entry.title, entry.page, getOutline(entry)]
  })
}

test('folders have the name and order of their index.md', () => {
  const tree = buildTree([
    createNote('z.md', 'Zed', 1),
    createNote('a.md', 'a10'),
    createNote('b.md', 'a9'),
    createNote('guides/index.md', 'Guides', 0),
    createNote('guides/x/y.md', 'Y'),
    createNote('index.md', 'Home', 2),
  ])
  expect(getOutline(tree)).toEqual([
    ['Guides', 'guides/index.md', [['x', null, ['Y']]]],
    'Zed',
    'a9',
    'a10',
  ])
  expect(tree).toMatchObject({ path: '', title: 'Home', page: 'index.md' })
})

test('finding the entry of a page', () => {
  const tree = buildTree([createNote('a.md', 'A'), createNote('b/index.md', 'B'), createNote('b/c.md', 'C')])
  expect(findPageEntry(tree, 'a.md')?.title).toBe('A')
  expect(findPageEntry(tree, 'b/index.md')).toMatchObject({ path: 'b', isFolder: true })
  expect(findPageEntry(tree, 'b/c.md')?.title).toBe('C')
  expect(findPageEntry(tree, 'b/gone.md')).toBeUndefined()
})

test('without an index.md, README.md is the page of its folder', () => {
  const tree = buildTree([
    createNote('api/README.md', 'The API'),
    createNote('web/README.md', 'About'),
    createNote('web/index.md', 'The web app'),
  ])
  expect(getOutline(tree)).toEqual([
    ['The API', 'api/README.md', []],
    ['The web app', 'web/index.md', ['About']],
  ])
})

test('a folder has text only when its index.md says more than a title', () => {
  const [plain, titled, written] = buildTree([
    createNote('a/x.md', 'X'),
    { ...createNote('b/index.md', 'B'), hasOnlyTitle: true },
    createNote('c/index.md', 'C'),
  ]).children
  expect([plain!.hasText, titled!.hasText, written!.hasText]).toEqual([false, false, true])
})

/** Moves an entry to an index, checks the resulting sequence, and returns the new orders by title. */
function moveAndGetOrders(notes: NoteSummary[], title: string, newIndex: number) {
  const entries = buildTree(notes).children
  const moved = entries.find((entry) => entry.title === title)!
  const newSequence = entries.filter((entry) => entry !== moved).toSpliced(newIndex, 0, moved)

  const newOrders = getNewOrders(newSequence, moved)
  for (const { entry, order } of newOrders) notes.find((note) => note.path === entry.path)!.order = order

  expect(buildTree(notes).children.map((entry) => entry.title)).toEqual(newSequence.map((entry) => entry.title))
  return Object.fromEntries(newOrders.map(({ entry, order }) => [entry.title, order]))
}

test('moving a page between pages without an order', () => {
  function createNotes() {
    return [createNote('a.md', 'A'), createNote('b.md', 'B'), createNote('c.md', 'C')]
  }
  expect(moveAndGetOrders(createNotes(), 'C', 0)).toEqual({ C: 10 })
  expect(moveAndGetOrders(createNotes(), 'A', 0)).toEqual({})
  expect(moveAndGetOrders(createNotes(), 'A', 1)).toEqual({ A: 20, B: 10 })
})

test('moving a page changes as few other pages as possible', () => {
  function createNotes() {
    return [
      createNote('a.md', 'A', 10),
      createNote('b.md', 'B', 20),
      createNote('c.md', 'C', 21),
      createNote('d.md', 'D'),
    ]
  }
  expect(moveAndGetOrders(createNotes(), 'C', 1)).toEqual({ C: 15 })
  expect(moveAndGetOrders(createNotes(), 'C', 0)).toEqual({ C: 0 })
  expect(moveAndGetOrders(createNotes(), 'D', 3)).toEqual({})
  expect(moveAndGetOrders(createNotes(), 'A', 2)).toEqual({ A: 31 })
  expect(moveAndGetOrders(createNotes(), 'A', 1)).toEqual({ A: 20, B: 10, C: 30 })
})
