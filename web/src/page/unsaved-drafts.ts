// A new page is only in localStorage until it is saved. It has no file name yet, so it gets a path that no page on the
// server can have, such as guides/new:lx3k2.md.

import { reactive } from 'vue'
import type { NoteSummary } from '../api'
import { getPageInfo } from '../engine'
import { getFileName, getFolder, isInFolder, joinPath } from '../paths'
import type { TextVersion } from './draft'

export interface UnsavedDraft {
  text: string
  /** The version that the text was made from, for merging with later ones. */
  base: TextVersion
}

/** A page starts with its title, so a new one has the mark of the heading already. */
export const NEW_PAGE_TEXT = '# '

const KEY_PREFIX = 'draft:'
const NEW_PAGE_PREFIX = 'new:'

/** The titles of the new pages in all spaces, by localStorage key. */
const newPageTitles = reactive(new Map<string, string>())

function getKey(space: string, path: string) {
  return `${KEY_PREFIX}${space}/${path}`
}

export function isNewPage(path: string) {
  return getFileName(path).startsWith(NEW_PAGE_PREFIX)
}

/** The path for the engine, which uses the file name for a page without a heading. */
export function getEnginePath(path: string) {
  return isNewPage(path) ? joinPath(getFolder(path), 'Untitled.md') : path
}

export function getUnsavedDraft(space: string, path: string) {
  return JSON.parse(localStorage.getItem(getKey(space, path)) ?? 'null') as UnsavedDraft | null
}

export function storeUnsavedDraft(space: string, path: string, draft: UnsavedDraft) {
  const key = getKey(space, path)
  localStorage.setItem(key, JSON.stringify(draft))
  if (isNewPage(path)) newPageTitles.set(key, getDraftTitle(path, draft))
}

export function deleteUnsavedDraft(space: string, path: string) {
  const key = getKey(space, path)
  localStorage.removeItem(key)
  newPageTitles.delete(key)
}

// ---- when pages move or go ----

/** `folder` can also be the path of a page. */
function getDraftPaths(space: string, folder: string) {
  const spacePrefix = getKey(space, '')
  const keys = Object.keys(localStorage).filter((key) => key.startsWith(spacePrefix))
  return keys.map((key) => key.slice(spacePrefix.length)).filter((path) => isInFolder(path, folder))
}

export function hasUnsavedDraftsIn(space: string, folder: string) {
  return getDraftPaths(space, folder).length > 0
}

export function deleteUnsavedDraftsIn(space: string, folder: string) {
  for (const path of getDraftPaths(space, folder)) deleteUnsavedDraft(space, path)
}

/** Called after a page or folder was moved. */
export function moveUnsavedDrafts(space: string, from: string, to: string) {
  for (const path of getDraftPaths(space, from)) {
    storeUnsavedDraft(space, to + path.slice(from.length), getUnsavedDraft(space, path)!)
    deleteUnsavedDraft(space, path)
  }
}

// ---- new pages ----

function getDraftTitle(path: string, draft: UnsavedDraft) {
  return getPageInfo(draft.text, getEnginePath(path)).title
}

/** Returns the path of the page. */
export function addNewPage(space: string, folder: string) {
  const path = joinPath(folder, `${NEW_PAGE_PREFIX}${Date.now().toString(36)}.md`)
  storeUnsavedDraft(space, path, { text: NEW_PAGE_TEXT, base: { text: '', version: 0 } })
  return path
}

/** Finds the new pages from earlier visits in localStorage. */
export function loadNewPages(space: string) {
  const spacePrefix = getKey(space, '')
  for (const key of Object.keys(localStorage)) {
    if (!key.startsWith(spacePrefix)) continue

    const path = key.slice(spacePrefix.length)
    const draft = isNewPage(path) ? getUnsavedDraft(space, path) : null
    if (draft) newPageTitles.set(key, getDraftTitle(path, draft))
  }
}

export function getNewPages(space: string): NoteSummary[] {
  const spacePrefix = getKey(space, '')
  const pages: NoteSummary[] = []
  for (const [key, title] of newPageTitles) {
    if (!key.startsWith(spacePrefix)) continue
    const path = key.slice(spacePrefix.length)
    pages.push({ path, title, description: '', order: null, version: 0, updatedAt: '', hasOnlyTitle: false })
  }
  return pages
}
