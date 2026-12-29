import { Copy, Download, FileDown, FilePlus, FolderInput, FolderPlus, History, Link, Trash2, Upload } from '@lucide/vue'
import { getBranchItems } from '../git/git-actions'
import { openShareDialog } from '../sharing/open-share-dialog'
import type { SpaceState } from '../space/space'
import { getSpaceMenu } from '../space/space-menu'
import type { TreeEntry } from '../space/tree'
import type { MenuItem } from '../ui/open-menu'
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
  openHistory,
} from './page-actions'
import { isNewPage } from './unsaved-drafts'

export function getPageMenu(space: SpaceState, entry: TreeEntry): MenuItem[][] {
  if (isNewPage(entry.path)) {
    return [[{ label: 'Discard', icon: Trash2, isDangerous: true, action: () => confirmAndDiscard(space, entry) }]]
  }

  const textItems = entry.page && entry.hasText ? getTextItems(space, entry.page) : []
  const isWholeSpace = entry.path === ''
  if (isWholeSpace) return [textItems, ...getSpaceMenu(space.details.value!, space)]
  if (entry.isFolder) return [getAddItems(space, entry), textItems, getFileItems(space, entry), getShareItems(space, entry), ...getPlaceItems(space, entry)]
  const download = { label: 'Download as markdown', icon: Download, action: () => downloadPage(space, entry.path) }
  return [[...textItems, download], getShareItems(space, entry), ...getPlaceItems(space, entry)]
}

function getTextItems(space: SpaceState, page: string): MenuItem[] {
  return [
    { label: 'Copy as markdown', icon: Copy, action: () => copyPage(space, page) },
    { label: 'Export to Word', icon: FileDown, action: () => exportPage(space, page) },
    { label: 'History', icon: History, action: () => openHistory(space, page) },
  ]
}

function getAddItems(space: SpaceState, folder: TreeEntry): MenuItem[] {
  if (!space.canWriteTo(folder.path)) return []
  return [
    { label: 'New page', icon: FilePlus, action: () => addPage(space, folder.path) },
    { label: 'New folder', icon: FolderPlus, action: () => addFolder(space, folder.path) },
  ]
}

function getFileItems(space: SpaceState, folder: TreeEntry): MenuItem[] {
  const download = { label: 'Download as .zip', icon: Download, action: () => space.api.downloadZip(folder.path) }
  if (!space.canWriteTo(folder.path)) return [download]
  return [
    { label: 'Import .md or .zip', icon: Upload, action: () => importIntoFolder(space, folder.path) },
    download,
  ]
}

function getShareItems(space: SpaceState, entry: TreeEntry): MenuItem[] {
  const isBranch = space.mainSlug.value !== space.slug
  if (!space.canWrite.value || isBranch) return []
  const kind = entry.isFolder ? 'folder' : 'page'
  const { path, title } = entry
  return [{ label: 'Share with a link', icon: Link, action: () => openShareDialog({ space: space.slug, path, title, kind }) }]
}

/** Two groups: move and delete. A folder that is connected to git has the actions of its branch. */
function getPlaceItems(space: SpaceState, entry: TreeEntry): MenuItem[][] {
  const move = { label: 'Move or rename', icon: FolderInput, action: () => moveOrRename(space, entry) }
  const openBranch = space.git.findOpenBranch(entry.path)
  if (openBranch?.connection.folder === entry.path) {
    // Moving the whole connected folder doesn't change git, so a read-only branch allows it too.
    return [space.canWrite.value ? [move] : [], getBranchItems(space, openBranch)]
  }

  if (!space.canWriteTo(entry.path)) return []
  return [[move], [{ label: 'Delete', icon: Trash2, isDangerous: true, action: () => confirmAndDelete(space, entry) }]]
}
