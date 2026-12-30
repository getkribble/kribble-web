import { Copy, Download, FileDown, FilePlus, FolderInput, FolderPlus, Link, Trash2, Upload } from '@lucide/vue'
import { getGitItems } from '../git/git-actions'
import { openShareDialog } from '../sharing/open-share-dialog'
import type { SpaceState } from '../space/space'
import { getSpaceMenu } from '../space/space-menu'
import type { TreeEntry } from '../space/tree'
import type { MenuGroup, MenuItem } from '../ui/open-menu'
import {
  addFolder,
  addPage,
  confirmAndDelete,
  confirmAndDiscard,
  copyPage,
  downloadPage,
  exportPage,
  importIntoFolder,
  moveOrRename,
} from './page-actions'
import { isNewPage } from './unsaved-drafts'

export function getPageMenu(space: SpaceState, entry: TreeEntry): MenuGroup[] {
  if (isNewPage(entry.path)) {
    return [{ items: [{ label: 'Discard', icon: Trash2, isDangerous: true, action: () => confirmAndDiscard(space, entry) }] }]
  }

  const textItems = entry.page && entry.hasText ? getTextItems(space, entry.page) : []
  const isWholeSpace = entry.path === ''
  if (isWholeSpace) return getSpaceMenu(space.details.value!, space, textItems)

  const download = entry.isFolder
    ? { label: 'Download as .zip', icon: Download, action: () => space.api.downloadZip(entry.path) }
    : { label: 'Download as markdown', icon: Download, action: () => downloadPage(space, entry.path) }
  return [
    { label: 'Add', items: entry.isFolder ? getAddItems(space, entry) : [] },
    { label: 'Share and export', items: [...getShareItems(space, entry), ...textItems, download] },
    { label: 'Version control', items: entry.isFolder ? getGitItems(space, entry.path) : [] },
    { label: entry.isFolder ? 'Folder' : 'Page', items: getPlaceItems(space, entry) },
  ]
}

function getTextItems(space: SpaceState, page: string): MenuItem[] {
  return [
    { label: 'Copy as markdown', icon: Copy, action: () => copyPage(space, page) },
    { label: 'Export to Word', icon: FileDown, action: () => exportPage(space, page) },
  ]
}

function getAddItems(space: SpaceState, folder: TreeEntry): MenuItem[] {
  if (!space.canWriteTo(folder.path)) return []
  return [
    { label: 'New page', icon: FilePlus, action: () => addPage(space, folder.path) },
    { label: 'New folder', icon: FolderPlus, action: () => addFolder(space, folder.path) },
    { label: 'Import .md or .zip', icon: Upload, action: () => importIntoFolder(space, folder.path) },
  ]
}

function getShareItems(space: SpaceState, entry: TreeEntry): MenuItem[] {
  const isBranch = space.mainSlug.value !== space.slug
  if (!space.canWrite.value || isBranch) return []
  const kind = entry.isFolder ? 'folder' : 'page'
  const { path, title } = entry
  return [{ label: 'Share with a link', icon: Link, action: () => openShareDialog({ space: space.slug, path, title, kind }) }]
}

function getPlaceItems(space: SpaceState, entry: TreeEntry): MenuItem[] {
  const move = { label: 'Move or rename', icon: FolderInput, action: () => moveOrRename(space, entry) }
  const isConnected = space.git.findOpenBranch(entry.path)?.connection.folder === entry.path
  // Moving the whole connected folder doesn't change git, so a read-only branch allows it too.
  if (isConnected) return space.canWrite.value ? [move] : []
  if (!space.canWriteTo(entry.path)) return []
  return [move, { label: 'Delete', icon: Trash2, isDangerous: true, action: () => confirmAndDelete(space, entry) }]
}
