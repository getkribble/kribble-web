import { readFile } from 'node:fs/promises'
import { join } from 'node:path'
import {
  getSortedFilePaths,
  getSortedPagePaths,
  isInAssets,
  type PageFolder,
  readPageFolder,
} from '@kribble/engine/page-folder'
import { writeFileInFolders } from '../files'
import { ConflictError, SpaceApi } from './api'
import { hashFile } from './file-hash'
import { findLoginForServer } from '../profiles'
import { type Report, reportConflict, throwForConflicts } from './pull'
import { NEVER_SYNCED, readState, type SyncState, writeState } from './state'

/**
 * Sends the pages and files that changed since the last pull. Never deletes on the server. Without the name of a
 * profile, it uses the one for the folder's server.
 */
export async function push(root: string, report: Report, profileName?: string) {
  const state = await readState(root)
  if (!state) throw new Error("this folder wasn't pulled from a server")
  const folder = await readPageFolder(root)
  const api = new SpaceApi(await findLoginForServer(state.server, profileName), state.space)

  const fileConflicts = await pushFiles(api, state, folder, report)
  const pageConflicts = await pushPages(api, state, folder, report)
  await writeState(root, state)
  throwForConflicts(fileConflicts + pageConflicts)
}

/** Returns the number of pages that couldn't be merged. */
async function pushPages(api: SpaceApi, state: SyncState, folder: PageFolder, report: Report) {
  let conflicts = 0
  for (const path of getSortedPagePaths(folder)) {
    const text = folder.pages.get(path)!
    const synced = state.pages[path]
    if (text === synced?.text) continue
    try {
      const saved = await api.saveOrMergePage(path, text, synced ?? NEVER_SYNCED)
      if (saved.text !== text) await writeFileInFolders(join(folder.root, path), saved.text)
      state.pages[path] = saved
    } catch (error) {
      if (!(error instanceof ConflictError)) throw error
      reportConflict(path, report)
      conflicts++
      continue
    }
    // After every page, so that an interrupted push can continue later.
    await writeState(folder.root, state)
    report(`sent      ${path}`)
  }
  return conflicts
}

/** Returns the number of files that changed on both sides. */
async function pushFiles(api: SpaceApi, state: SyncState, folder: PageFolder, report: Report) {
  const hashesOnServer = new Map((await api.listFiles()).map(({ path, hash }) => [path, hash]))
  let conflicts = 0
  for (const path of getSortedFilePaths(folder)) {
    if (!isInAssets(path)) continue
    const file = join(folder.root, path)
    const hash = await hashFile(file)
    if (state.files[path] === hash) continue
    const hashOnServer = hashesOnServer.get(path)
    if (hashOnServer !== hash) {
      const hasChangeOnServer = hashOnServer !== undefined && hashOnServer !== state.files[path]
      if (hasChangeOnServer) {
        reportConflict(path, report)
        conflicts++
        continue
      }
      await api.uploadFile(path, await readFile(file))
      report(`sent      ${path}`)
    }
    state.files[path] = hash
  }
  return conflicts
}
