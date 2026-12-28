import { rm } from 'node:fs/promises'
import { getPageInfo, merge, parsePage } from '@kribble/engine'
import { readFileIfExists, writeFileInFolders } from '../files'
import { type ListedPage, type ServerFile, SpaceApi } from './api'
import { hashFileIfExists } from './file-hash'
import { findLogin, findLoginForServer } from '../profiles'
import { cleanPath, isIn } from './space-path'
import { getLocalPath, NEVER_SYNCED, readState, type SyncState, writeState } from './state'

export type Report = (line: string) => void

export interface PullOptions {
  /** Pages and folders to get, instead of the whole space. */
  onlyPaths?: string[]
  /** Without it, a folder that was pulled before uses the profile for its server. */
  profileName?: string
}

/** One at a time, a big space takes minutes, because each request waits for the network. */
const MAX_DOWNLOADS_AT_ONCE = 10

/**
 * Writes a space's pages and files into a folder, and merges local changes. A page that can't be merged stays as it
 * is and is reported, like a file that changed on both sides.
 *
 * With `onlyPaths`, it gets only these pages and folders, and the files that their pages use. The rest of the local
 * folder stays as it is.
 */
export async function pull(space: string, root: string, report: Report, { onlyPaths = [], profileName }: PullOptions = {}) {
  const savedState = await readState(root)
  const login = await (savedState ? findLoginForServer(savedState.server, profileName) : findLogin(profileName))
  const state: SyncState = savedState ?? { server: login.server, space, pages: {}, files: {} }
  if (state.space !== space) {
    throw new Error(`${root} contains the space ${state.space} of ${state.server}; choose another folder`)
  }
  const api = new SpaceApi(login, space)
  const wantedPaths = onlyPaths.map(cleanPath)
  const isWanted = (path: string) => wantedPaths.length === 0 || wantedPaths.some((wanted) => isIn(path, wanted))

  const allPages = await api.listPages()
  const knownPaths = [...allPages.map(({ path }) => path), ...Object.keys(state.pages)]
  const missingPath = wantedPaths.find((wanted) => !knownPaths.some((path) => isIn(path, wanted)))
  if (missingPath !== undefined) throw new Error(`the space has no page or folder ${missingPath}`)

  const pages = allPages.filter(({ path }) => isWanted(path))
  const pageConflicts = await pullPages(api, state, root, pages, report)
  await removeDeletedPages(state, root, allPages, isWanted, report)

  const usedPaths = wantedPaths.length === 0 ? new Set() : getLinkedPaths(state, pages)
  const files = (await api.listFiles()).filter(({ path }) => isWanted(path) || usedPaths.has(path))
  const fileConflicts = await pullFiles(api, state, root, files, report)
  await writeState(root, state)
  throwForConflicts(pageConflicts + fileConflicts)
}

/** Paths of pages and files. */
function getLinkedPaths(state: SyncState, pages: ListedPage[]) {
  return new Set(pages.flatMap(({ path }) => getPageInfo(parsePage(state.pages[path]?.text ?? ''), path).links))
}

/** Returns the number of conflicts. `pullItem` returns true for one. */
async function pullTogether<Item>(items: Item[], pullItem: (item: Item) => Promise<boolean>) {
  let conflicts = 0
  for (let start = 0; start < items.length; start += MAX_DOWNLOADS_AT_ONCE) {
    const results = await Promise.all(items.slice(start, start + MAX_DOWNLOADS_AT_ONCE).map(pullItem))
    conflicts += results.filter((isConflict) => isConflict).length
  }
  return conflicts
}

/** Reports a path that must not be written to, so that the others are still pulled. */
async function findLocalPath(root: string, path: string, report: Report) {
  try {
    return await getLocalPath(root, path)
  } catch (error) {
    report(`skipped   ${path}: ${(error as Error).message}`)
    return undefined
  }
}

/** Returns the number of pages that couldn't be merged. */
async function pullPages(api: SpaceApi, state: SyncState, root: string, pages: ListedPage[], report: Report) {
  const changedPages = pages.filter(({ path, version }) => state.pages[path]?.version !== version)
  return pullTogether(changedPages, async ({ path }) => {
    const file = await findLocalPath(root, path, report)
    if (!file) return false
    const synced = state.pages[path] ?? NEVER_SYNCED

    const page = await api.getPage(path)
    const localText = await readFileIfExists(file)
    const text = localText === undefined ? page.text : merge(synced.text, localText, page.text)
    if (text === undefined) {
      reportConflict(path, report)
      return true
    }
    await writeFileInFolders(file, text)
    state.pages[path] = { version: page.version, text: page.text }
    report(`got       ${path}`)
    return false
  })
}

/** Keeps pages that were changed locally. */
async function removeDeletedPages(
  state: SyncState,
  root: string,
  pages: ListedPage[],
  isWanted: (path: string) => boolean,
  report: Report,
) {
  const pathsOnServer = new Set(pages.map((page) => page.path))
  for (const [path, synced] of Object.entries(state.pages)) {
    if (pathsOnServer.has(path) || !isWanted(path)) continue
    const file = await getLocalPath(root, path)
    if ((await readFileIfExists(file)) === synced.text) {
      await rm(file)
      report(`deleted   ${path}`)
    }
    delete state.pages[path]
  }
}

/** Returns the number of files that changed on both sides. */
async function pullFiles(api: SpaceApi, state: SyncState, root: string, files: ServerFile[], report: Report) {
  const changedFiles = files.filter(({ path, hash }) => state.files[path] !== hash)
  return pullTogether(changedFiles, async ({ path, hash }) => {
    const file = await findLocalPath(root, path, report)
    if (!file) return false
    const localHash = await hashFileIfExists(file)
    if (localHash !== hash) {
      const hasLocalChange = localHash !== undefined && localHash !== state.files[path]
      if (hasLocalChange) {
        reportConflict(path, report)
        return true
      }
      await writeFileInFolders(file, await api.getFile(path))
      report(`got       ${path}`)
    }
    state.files[path] = hash
    return false
  })
}

export function reportConflict(path: string, report: Report) {
  report(`conflict  ${path}: changed here and on the server`)
}

export function throwForConflicts(conflicts: number) {
  if (conflicts === 0) return
  throw new Error('nothing was overwritten; to have both versions, rename yours and pull again')
}
