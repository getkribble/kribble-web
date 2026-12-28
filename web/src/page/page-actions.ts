// Errors propagate through the event handlers to main.ts, which shows them.
import { copyText } from '../page-ui'
import type { ImportResult, Note } from '../api'
import { pickFile, saveFile } from '../browser'
import { getPageInfo, setPageSetting } from '../engine'
import { formatCount } from '../format'
import { getFileName, getFolder, isInFolder, joinPath, toFileName } from '../paths'
import { router } from '../router'
import { removeRecentPage } from '../search/recent-pages'
import type { SpaceState } from '../space/space'
import { findFolder, getNewOrders, type NewOrder, type TreeEntry } from '../space/tree'
import { showMessage } from '../ui/messages'
import { openConfirmation, openDialog } from '../ui/open-dialog'
import {
  addNewPage,
  deleteUnsavedDraft,
  deleteUnsavedDraftsIn,
  getUnsavedDraft,
  hasUnsavedDraftsIn,
  isNewPage,
  moveUnsavedDrafts,
} from './unsaved-drafts'
import { exportToWord } from './word-export'

// ---- new pages and folders ----

/** The page isn't on the server until the user saves it. */
export function addPage(space: SpaceState, folder: string) {
  const path = addNewPage(space.slug, folder || space.topFolder.value)
  void router.push(space.getPageAddress(path))
}

export async function addFolder(space: SpaceState, parentFolder: string) {
  const values = await openDialog({
    title: 'New folder',
    button: 'Create',
    fields: [{ name: 'name', label: 'Name' }],
  })
  if (!values?.name) return

  const folder = joinPath(parentFolder || space.topFolder.value, toFileName(values.name))
  const path = space.getFolderPage(folder)
  await space.api.saveNote(path, `# ${values.name}\n\n`, 0)
  await space.load()
  await router.push(space.getPageAddress(path))
}

/** For a folder without a text. */
export function openFolderText(space: SpaceState, folder: string) {
  return router.replace({ path: space.getPageAddress(folder), query: { edit: '1' } })
}

/** Deletes a new page that was never on the server. */
export async function discardNewPage(space: SpaceState, path: string) {
  const isOpen = space.currentPath.value === path
  deleteUnsavedDraft(space.slug, path)
  if (isOpen) await router.replace(space.getPageAddress(getFolder(path)))
}

export async function confirmAndDiscard(space: SpaceState, entry: TreeEntry) {
  if (await confirmDiscardNewPage(entry.title)) await discardNewPage(space, entry.path)
}

export function confirmDiscardNewPage(title: string) {
  return openConfirmation({
    title: `Discard ${title}?`,
    text: 'This page was never saved and can’t be restored.',
    button: 'Discard',
    isDangerous: true,
  })
}

// ---- moving ----

export async function moveOrRename(space: SpaceState, { path }: TreeEntry) {
  const values = await openDialog({
    title: 'Move or rename',
    button: 'Move',
    fields: [{ name: 'path', label: 'New path', value: path, hint: 'Links to this path are updated.' }],
  })
  const newPath = values?.path
  if (!newPath || newPath === path) return

  const needsExtension = path.endsWith('.md') && !newPath.endsWith('.md')
  await move(space, path, needsExtension ? `${newPath}.md` : newPath)
}

async function move(space: SpaceState, from: string, to: string) {
  const openPath = space.currentPath.value
  await space.api.move(from, to)
  moveUnsavedDrafts(space.slug, from, to)
  await space.load()
  removeRecentPage(space.slug, from)

  if (isInFolder(openPath, from)) {
    const newOpenPath = to + openPath.slice(from.length)
    await router.push(space.getPageAddress(newOpenPath))
  }
}

/** Moves a page or folder into a folder, where its order and title define its position. Returns its new path. */
export async function moveIntoFolder(space: SpaceState, moved: TreeEntry, folder: string) {
  const path = joinPath(folder || space.topFolder.value, getFileName(moved.path))
  if (path !== moved.path) await move(space, moved.path, path)
  return path
}

/** Moves a page or folder before another entry in a folder, or to the end for null. */
export async function moveToPosition(space: SpaceState, moved: TreeEntry, folder: string, nextEntry: TreeEntry | null) {
  const path = await moveIntoFolder(space, moved, folder)

  // New pages have no file to store an order in.
  const entries = findFolder(space.tree.value, folder)!.children.filter((entry) => !isNewPage(entry.path))
  const entry = entries.find((other) => other.path === path)!
  const newSequence = entries.filter((other) => other !== entry)
  const index = nextEntry ? newSequence.findIndex((other) => other.path === nextEntry.path) : newSequence.length
  newSequence.splice(index, 0, entry)

  await Promise.all(getNewOrders(newSequence, entry).map((newOrder) => saveOrder(space, newOrder)))
  await space.load()
}

/** Writes the order of an entry into its page. A folder without its own page gets one. */
async function saveOrder(space: SpaceState, { entry, order }: NewOrder) {
  let page: Pick<Note, 'path' | 'text' | 'version'>
  if (entry.page) page = await space.api.getNote(entry.page)
  else page = { path: space.getFolderPage(entry.path), text: `# ${entry.title}\n`, version: 0 }
  await space.api.saveNote(page.path, setPageSetting(page.text, 'order', order), page.version)
}

// ---- deleting ----

export async function confirmAndDelete(space: SpaceState, { path, title }: TreeEntry) {
  const draftText = hasUnsavedDraftsIn(space.slug, path) ? ' Changes that aren’t saved will be lost.' : ''
  const isConfirmed = await openConfirmation({
    title: `Delete ${title}?`,
    text: `It can be restored from the trash for 30 days.${draftText}`,
    button: 'Delete',
    isDangerous: true,
  })
  if (!isConfirmed) return

  const openPath = space.currentPath.value
  await space.api.deleteNote(path)
  deleteUnsavedDraftsIn(space.slug, path)
  await space.load()
  removeRecentPage(space.slug, path)
  if (isInFolder(openPath, path)) await router.push(`/s/${space.slug}/`)
}

// ---- files in and out ----

/** Accepts a markdown file or a zip. */
export async function importIntoFolder(space: SpaceState, folder: string) {
  const file = await pickFile('.md,.zip')
  if (!file) return

  showMessage('Importing…')
  const result = await space.api.importFile(folder || space.topFolder.value, file)
  await space.load()
  await router.push(space.getPageAddress(result.path))
  showMessage(describeImport(result))
}

export async function downloadPage(space: SpaceState, path: string) {
  checkIsSaved(space, path)
  const { text } = await space.api.getNote(path)
  saveFile(new Blob([text], { type: 'text/markdown' }), getFileName(path))
}

export async function exportPage(space: SpaceState, path: string) {
  checkIsSaved(space, path)
  const { text } = await space.api.getNote(path)
  await exportToWord(space, path, getPageInfo(text, path).other ?? {})
}

/** Includes unsaved changes. */
export async function copyPage(space: SpaceState, path: string) {
  const page = getUnsavedDraft(space.slug, path) ?? space.getCachedNote(path) ?? (await space.api.getNote(path))
  await copyText(page.text)
  showMessage('Page copied as Markdown.')
}

/** For actions that use the page on the server. */
function checkIsSaved(space: SpaceState, path: string) {
  if (getUnsavedDraft(space.slug, path)) throw new Error('Save or cancel your changes to this page first.')
}

/** OpenPage opens the history for this address. */
export async function openHistory(space: SpaceState, path: string) {
  const location = { path: space.getPageAddress(path), query: { history: '1' } }
  const isOpen = space.currentPath.value === path
  if (isOpen) await router.replace(location)
  else await router.push(location)
}

function describeImport(result: ImportResult) {
  const files = result.files > 0 ? ` and ${formatCount(result.files, 'file')}` : ''
  const sentences = [`Imported ${formatCount(result.pages, 'page')}${files}.`]
  if (result.leftOut > 0) {
    sentences.push(`${formatCount(result.leftOut, 'other file')} skipped, because no page uses them.`)
  }
  if (result.problems > 0) {
    sentences.push(`${formatCount(result.problems, 'issue')} found. Edit the pages to see them.`)
  }
  return sentences.join(' ')
}
