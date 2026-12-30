import { Download, FilePlus, FolderPlus, Globe, Link, Settings, Trash2, Upload } from '@lucide/vue'
import { createSpaceApi, type Space } from '../api'
import { addFolder, addPage, importIntoFolder } from '../page/page-actions'
import { router } from '../router'
import { openShareDialog } from '../sharing/open-share-dialog'
import type { MenuGroup, MenuItem } from '../ui/open-menu'
import type { SpaceState } from './space'

type SpaceAction = (space: SpaceState) => unknown

/** The chosen action for a space that wasn't open. It runs once the space has loaded. */
let waitingAction: SpaceAction | null = null

/**
 * `openSpace` is null on the home page.
 * @param textItems for the text of the space's own page
 */
export function getSpaceMenu(space: Space, openSpace: SpaceState | null, textItems: MenuItem[] = []): MenuGroup[] {
  const { slug } = space
  const canManagePages = space.role === 'writer' || space.role === 'owner'
  // Pages on a read-only git branch can't be changed. That is only known of the open space.
  const canWrite = openSpace?.slug === slug ? openSpace.canWriteTo(openSpace.topFolder.value) : canManagePages
  const isBranch = space.parent !== null

  async function doInSpace(action: SpaceAction) {
    if (openSpace?.slug === slug) {
      await action(openSpace)
      return
    }
    waitingAction = action
    await router.push(`/s/${slug}/`)
  }

  function addToSpace(add: SpaceAction) {
    return doInSpace((opened) => {
      // Only known once the space is open.
      if (!opened.canWriteTo(opened.topFolder.value)) throw new Error('This branch is read-only.')
      return add(opened)
    })
  }

  const addItems = [
    { label: 'New page', icon: FilePlus, action: () => addToSpace((opened) => addPage(opened, '')) },
    { label: 'New folder', icon: FolderPlus, action: () => addToSpace((opened) => addFolder(opened, '')) },
    { label: 'Import .md or .zip', icon: Upload, action: () => addToSpace((opened) => importIntoFolder(opened, '')) },
  ]
  const download = { label: 'Download as .zip', icon: Download, action: () => createSpaceApi(slug).downloadZip('') }
  const share = {
    label: 'Share with a link',
    icon: Link,
    action: () => openShareDialog({ space: slug, path: '', title: space.name, kind: 'space' }),
  }
  const sites = {
    label: 'Sites',
    icon: Globe,
    action: () => doInSpace((opened) => (opened.sites.isDialogOpen.value = true)),
  }
  const trash = { label: 'Trash', icon: Trash2, action: () => router.push(`/s/${slug}/-/trash`) }
  const settings = {
    label: isBranch ? 'Branch sites' : 'Space settings',
    icon: Settings,
    action: () => router.push(`/s/${slug}/-/settings`),
  }
  return [
    { label: 'Add', items: canWrite ? addItems : [] },
    { label: 'Share and export', items: [...(canManagePages && !isBranch ? [share] : []), ...textItems, download] },
    { label: 'Space', items: canManagePages ? [...(isBranch || space.isPersonal ? [] : [sites]), trash, settings] : [settings] },
  ]
}

/** Space.vue calls this after loading, also after an error. */
export async function doWaitingAction(space: SpaceState) {
  const action = waitingAction
  waitingAction = null
  if (!action || !space.details.value) return
  await action(space)
}
