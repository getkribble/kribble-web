import { ExternalLink, FolderGit2, GitBranch as BranchIcon, GitBranchPlus, RefreshCw, Unplug, X } from '@lucide/vue'
import { createSpaceApi, type GitBranch, type GitConnection } from '../api'
import { formatCount } from '../format'
import { getPageAddress, isInFolder } from '../paths'
import { router } from '../router'
import type { SpaceState } from '../space/space'
import { showMessage } from '../ui/messages'
import { openConfirmation, openDialog } from '../ui/open-dialog'
import type { MenuItem } from '../ui/open-menu'
import { getPullRequestAddress, getRepositoryName, type OpenBranch } from './git-state'

const FETCH_CHECK_INTERVAL_MS = 300
/** A fetch continues on the server after this. */
const MAX_FETCH_WAIT_MS = 120_000

// ---- going to another branch ----

async function chooseBranch(space: SpaceState, { connection, branch }: OpenBranch) {
  const names = await space.api.getBranchNames(connection.id)
  const values = await openDialog({
    title: 'Open another branch',
    text: 'This only changes the branch for you.',
    button: 'Open',
    fields: [{
      name: 'branch',
      label: `Branch of ${getRepositoryName(connection)}`,
      value: branch.name,
      choices: names.map((name) => ({ value: name, label: name })),
    }],
  })
  if (values) await openBranch(space, connection, values.branch!)
}

async function addBranch(space: SpaceState, { connection }: OpenBranch) {
  const values = await openDialog({
    title: 'New branch',
    text: `Created from the latest commit on ${connection.branches.find((branch) => branch.isMain)!.name}.`,
    button: 'Create',
    fields: [{ name: 'branch', label: 'Name' }],
  })
  if (values?.branch) await openBranch(space, connection, values.branch, true)
}

/** Opens a page of a read-only branch in the editor, on a new branch. */
export async function editOnNewBranch(space: SpaceState, { connection, branch }: OpenBranch) {
  const values = await openDialog({
    title: 'Edit on a branch',
    text: `${branch.name} is protected. Create a branch for your changes and merge it with a pull request.`,
    button: 'Create and edit',
    fields: [{ name: 'branch', label: 'Branch name' }],
  })
  if (!values?.branch) return

  const { id } = await space.api.openBranch(connection.id, values.branch, true)
  await goToBranch(space, id, true)
}

async function openBranch(space: SpaceState, connection: GitConnection, name: string, isNew = false) {
  const { id } = await space.api.openBranch(connection.id, name, isNew)
  await goToBranch(space, id)
}

/** Opens the current page on another branch, or the connected folder when it has no such page. */
async function goToBranch(space: SpaceState, branchId: string, isEditing = false) {
  // The first fetch of a branch takes a moment.
  const { connection, branch } = await waitForBranch(space, branchId, (branch) => branch.checkedAt !== null)
  const notes = await createSpaceApi(branch.space).getNotes()
  if (notes.length === 0 && branch.error) throw new Error(branch.error)

  const path = space.currentPath.value
  const hasPage = notes.some((note) => note.path === path)
  const address = hasPage
    ? getPageAddress(branch.space, path, space.isFolderPage(path))
    : getPageAddress(branch.space, connection.folder)
  await router.push({ path: address, query: hasPage && isEditing ? { edit: '1' } : {} })
}

async function waitForBranch(space: SpaceState, branchId: string, isReady: (branch: GitBranch) => boolean): Promise<OpenBranch> {
  const end = Date.now() + MAX_FETCH_WAIT_MS
  while (Date.now() < end) {
    await space.git.load()
    for (const connection of space.git.connections.value) {
      const branch = connection.branches.find(({ id }) => id === branchId)
      if (branch && isReady(branch)) return { connection, branch }
    }
    await new Promise((resolve) => setTimeout(resolve, FETCH_CHECK_INTERVAL_MS))
  }
  throw new Error('The branch is still being fetched. Try again in a few minutes.')
}

export function goToMainBranch(space: SpaceState, { connection }: OpenBranch) {
  return goToBranch(space, connection.branches.find((branch) => branch.isMain)!.id)
}

// ---- the branch itself ----

export async function fetchNow(space: SpaceState, { branch }: OpenBranch) {
  await space.api.fetchBranch(branch.id)
  const synced = await waitForBranch(space, branch.id, ({ isSyncing }) => !isSyncing)
  if (synced.branch.error) throw new Error(synced.branch.error)
  showMessage(`${branch.name} is up to date.`)
}

async function closeBranch(space: SpaceState, openBranch: OpenBranch) {
  const { branch } = openBranch
  const count = branch.uncommittedPaths.length
  const isConfirmed = count === 0 || (await openConfirmation({
    title: `Close ${branch.name}?`,
    text: `${formatCount(count, 'page')} not in git yet will be lost. The branch is not deleted in git.`,
    button: 'Close anyway',
    isDangerous: true,
  }))
  if (!isConfirmed) return

  await goToMainBranch(space, openBranch)
  await space.api.closeBranch(branch.id)
}

// ---- connections ----

export async function confirmAndDisconnect(space: SpaceState, connection: GitConnection) {
  const isConfirmed = await openConfirmation({
    title: `Disconnect ${connection.folder || 'the space'}?`,
    text: 'The pages are kept as regular pages, and the repository is not changed. Changes on other branches that are not in git yet will be lost.',
    button: 'Disconnect',
    isDangerous: true,
  })
  if (!isConfirmed) return

  await space.api.disconnectRepository(connection.id)
  await space.load()
}

/** GitSettings opens its form for this address. */
function openConnectForm(space: SpaceState, folder: string) {
  return router.push({ path: `/s/${space.slug}/-/settings`, query: { connect: folder }, hash: '#git' })
}

// ---- menus ----

/** Empty for a folder inside a connected one. */
export function getGitItems(space: SpaceState, folder: string): MenuItem[] {
  const openBranch = space.git.findOpenBranch(folder)
  if (!openBranch) {
    const hasConnectionInside = space.git.connections.value.some((connection) => isInFolder(connection.folder, folder))
    const canConnect = Boolean(space.git.allowedAddresses.value?.length) && !hasConnectionInside
    return canConnect ? [{ label: 'Connect a repository', icon: FolderGit2, action: () => openConnectForm(space, folder) }] : []
  }

  const { connection, branch } = openBranch
  if (connection.folder !== folder) return []
  const items = getBranchItems(space, openBranch)
  if (space.isOwner.value && branch.isMain) {
    items.push({ label: 'Disconnect', icon: Unplug, isDangerous: true, action: () => confirmAndDisconnect(space, connection) })
  }
  return items
}

export function getBranchItems(space: SpaceState, openBranch: OpenBranch): MenuItem[] {
  const { branch } = openBranch
  const canWrite = space.canWrite.value
  const pullRequestAddress = getPullRequestAddress(openBranch)
  const items: MenuItem[] = [
    { label: 'Fetch now', icon: RefreshCw, action: () => fetchNow(space, openBranch) },
    { label: 'Open another branch', icon: BranchIcon, action: () => chooseBranch(space, openBranch) },
  ]
  if (canWrite) items.push({ label: 'New branch', icon: GitBranchPlus, action: () => addBranch(space, openBranch) })
  if (pullRequestAddress) {
    items.push({ label: 'Open a pull request', icon: ExternalLink, action: () => window.open(pullRequestAddress, '_blank', 'noopener') })
  }
  if (canWrite && !branch.isMain) {
    items.push({ label: 'Close this branch', icon: X, action: () => closeBranch(space, openBranch) })
  }
  return items
}
