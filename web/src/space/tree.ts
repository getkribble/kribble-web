// A folder exists as long as it has pages. Its index.md or README.md is its own page, with its name and text. The space
// itself is the top folder, with the empty path.

import type { NoteSummary } from '../api'
import { findFolderPage, isFolderPage } from '../engine'
import { getFileName, getFolder, isInFolder } from '../paths'

export interface TreeEntry {
  path: string
  title: string
  description: string
  /** The path of the page with its text. Null for a folder without one. */
  page: string | null
  /** Empty for a folder without its own page. */
  updatedAt: string
  children: TreeEntry[]
  /** Infinity for a page without an order. */
  order: number
  isFolder: boolean
  /** False for a folder without a text. */
  hasText: boolean
}

export interface NewOrder {
  entry: TreeEntry
  order: number
}

/** The gap between two orders, for pages that are moved in between later. */
const ORDER_STEP = 10

export function buildTree(notes: NoteSummary[]): TreeEntry {
  const root = createFolderEntry('')
  const folders = new Map([['', root]])
  const paths = new Set(notes.map((note) => note.path))

  function getOrAddFolder(path: string): TreeEntry {
    const existing = folders.get(path)
    if (existing) return existing

    const folder = createFolderEntry(path)
    folders.set(path, folder)
    getOrAddFolder(getFolder(path)).children.push(folder)
    return folder
  }

  for (const note of notes) {
    const { path, title, description, updatedAt } = note
    const order = note.order ?? Infinity
    const folder = getOrAddFolder(getFolder(path))
    if (isFolderPage(path, (other) => paths.has(other))) {
      Object.assign(folder, { title, description, updatedAt, order, page: path, hasText: !note.hasOnlyTitle })
    } else {
      folder.children.push({
        path, title, description, updatedAt, order, page: path, children: [], isFolder: false, hasText: true,
      })
    }
  }

  sortEntries(root.children)
  return root
}

function createFolderEntry(path: string): TreeEntry {
  return {
    path,
    title: getFileName(path),
    description: '',
    page: null,
    updatedAt: '',
    children: [],
    order: Infinity,
    isFolder: true,
    hasText: false,
  }
}

function sortEntries(entries: TreeEntry[]) {
  entries.sort(compareEntries)
  for (const entry of entries) sortEntries(entry.children)
}

/** By order, then by title. The engine sorts the menus of a site the same way. */
function compareEntries(a: TreeEntry, b: TreeEntry) {
  if (a.order !== b.order) return a.order - b.order
  return a.title.localeCompare(b.title, undefined, { sensitivity: 'base', numeric: true })
}

/** The folders below `top` that lead to a path, including the path itself when it is a folder. */
export function getFolderChain(top: TreeEntry, path: string): TreeEntry[] {
  const folder = top.children.find((entry) => entry.isFolder && isInFolder(path, entry.path))
  return folder ? [folder, ...getFolderChain(folder, path)] : []
}

export function findFolder(tree: TreeEntry, path: string) {
  return [tree, ...getFolderChain(tree, path)].find((folder) => folder.path === path)
}

/** The path of the page or folder at an address. For a folder with its own page, the path of that page. */
export function getPathOfAddress(address: string, hasPage: (path: string) => boolean) {
  if (address && !address.endsWith('/') && hasPage(`${address}.md`)) return `${address}.md`

  const folder = address.replace(/\/$/, '')
  return findFolderPage(folder, hasPage) ?? folder
}

/** The page of a folder has the entry of the folder. */
export function findPageEntry(tree: TreeEntry, page: string) {
  const folder = findFolder(tree, getFolder(page))
  return folder?.page === page ? folder : folder?.children.find((entry) => entry.page === page)
}

/**
 * The orders to write into pages so that they sort like `entries`, after `moved` was moved. Usually only
 * the moved one gets a new order, because of the gaps between the others.
 */
export function getNewOrders(entries: TreeEntry[], moved: TreeEntry): NewOrder[] {
  const isSorted = entries.every((entry, i) => i === 0 || compareEntries(entries[i - 1]!, entry) <= 0)
  if (isSorted) return []

  const index = entries.indexOf(moved)
  const previousOrder = entries[index - 1]?.order ?? -Infinity
  const nextOrder = entries[index + 1]?.order ?? Infinity
  const hasRoom = previousOrder < Infinity && nextOrder - previousOrder > 1
  if (hasRoom) return [{ entry: moved, order: getOrderBetween(previousOrder, nextOrder) }]

  // Pages without an order come last, so everything before the moved one needs an order too.
  const lastWithOrder = entries.findLastIndex((entry) => entry !== moved && entry.order < Infinity)
  return entries
    .slice(0, Math.max(index, lastWithOrder) + 1)
    .map((entry, i) => ({ entry, order: (i + 1) * ORDER_STEP }))
    .filter(({ entry, order }) => entry.order !== order)
}

/** `previous` is -Infinity at the start, and `next` is Infinity at the end or before pages without an order. */
function getOrderBetween(previous: number, next: number) {
  const hasPrevious = previous > -Infinity
  const hasNext = next < Infinity
  if (hasPrevious && hasNext) return Math.floor((previous + next) / 2)
  if (hasPrevious) return previous + ORDER_STEP
  if (hasNext) return next - ORDER_STEP
  return ORDER_STEP
}
