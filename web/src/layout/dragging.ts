import { shallowRef } from 'vue'
import { moveIntoFolder, moveToPosition } from '../page/page-actions'
import { isNewPage } from '../page/unsaved-drafts'
import { getFolder } from '../paths'
import type { SpaceState } from '../space/space'
import { findFolder, type TreeEntry } from '../space/tree'

interface DropTarget {
  /** The empty path is the space itself, for a move to its top folder. */
  entry: TreeEntry
  position: 'before' | 'into' | 'after'
}

/** How long an entry is held over a closed folder before that opens. */
const OPEN_FOLDER_DELAY_MS = 700

const draggedEntry = shallowRef<TreeEntry | null>(null)
const dropTarget = shallowRef<DropTarget | null>(null)
let openFolderTimer: ReturnType<typeof setTimeout> | undefined

export function canDrag(space: SpaceState, entry: TreeEntry) {
  return space.canWriteTo(entry.path) && !isNewPage(entry.path)
}

export function onDragStart(event: DragEvent, entry: TreeEntry) {
  draggedEntry.value = entry
  event.dataTransfer!.effectAllowed = 'move'
}

export function onDragOver(event: DragEvent, space: SpaceState, entry: TreeEntry) {
  const dragged = draggedEntry.value
  if (!dragged || !canDropOn(space, dragged, entry)) return
  event.preventDefault() // marks a valid drop target

  const position = getDropPosition(event, space, entry)
  const isSameTarget = dropTarget.value?.entry === entry && dropTarget.value.position === position
  if (isSameTarget) return

  onDragLeave()
  dropTarget.value = { entry, position }
  if (position === 'into') {
    openFolderTimer = setTimeout(() => space.openFolders.add(entry.path), OPEN_FOLDER_DELAY_MS)
  }
}

function canDropOn(space: SpaceState, dragged: TreeEntry, entry: TreeEntry) {
  const isItself = entry.path === dragged.path
  const isInsideDragged = entry.path.startsWith(`${dragged.path}/`)
  return space.canWriteTo(entry.path || space.topFolder.value) && !isItself && !isInsideDragged && !isNewPage(entry.path)
}

function getDropPosition(event: DragEvent, space: SpaceState, entry: TreeEntry) {
  if (entry.path === '') return 'into'

  const row = (event.currentTarget as HTMLElement).getBoundingClientRect()
  const fraction = (event.clientY - row.top) / row.height
  if (!entry.isFolder) return fraction < 0.5 ? 'before' : 'after'

  if (fraction < 0.25) return 'before'
  // The content of an open folder is right below it, so there is no "after".
  if (fraction > 0.75 && !space.openFolders.has(entry.path)) return 'after'
  return 'into'
}

export function onDragLeave() {
  clearTimeout(openFolderTimer)
  dropTarget.value = null
}

export function onDragEnd() {
  onDragLeave()
  draggedEntry.value = null
}

export async function onDrop(event: DragEvent, space: SpaceState) {
  const dragged = draggedEntry.value
  const target = dropTarget.value
  onDragEnd()
  if (!dragged || !target) return
  event.preventDefault()

  const { entry, position } = target
  if (position === 'into') {
    await moveIntoFolder(space, dragged, entry.path)
    return
  }

  const folder = getFolder(entry.path)
  const siblings = findFolder(space.tree.value, folder)?.children ?? []
  const otherEntries = siblings.filter((other) => other.path !== dragged.path)
  // By path, because the entries are new objects after a reload.
  const targetIndex = otherEntries.findIndex((other) => other.path === entry.path)
  if (targetIndex === -1) return

  const nextIndex = position === 'after' ? targetIndex + 1 : targetIndex
  const nextEntry = otherEntries.slice(nextIndex).find((other) => !isNewPage(other.path)) ?? null
  await moveToPosition(space, dragged, folder, nextEntry)
}

export function getDropClass(entry: TreeEntry) {
  const target = dropTarget.value
  return target?.entry.path === entry.path ? `drop-${target.position}` : ''
}
