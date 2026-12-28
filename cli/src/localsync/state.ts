// The hidden file in a pulled folder, such as .kribble.json. It has the state of the server at the last pull or push,
// to detect changes on either side.

import { lstat } from 'node:fs/promises'
import { join } from 'node:path'
import { isIgnoredName } from '@kribble/engine/page-folder'
import { readFileIfExists, writeFileInFolders } from '../files'
import { COMMAND } from '../product'

export interface SyncState {
  server: string
  space: string
  pages: Record<string, SyncedPage>
  /** Hashes by path. */
  files: Record<string, string>
}

export interface SyncedPage {
  version: number
  text: string
}

/** The base of a page that was never on the server. */
export const NEVER_SYNCED: SyncedPage = { version: 0, text: '' }

/** Undefined for a folder that was never pulled. */
export async function readState(root: string): Promise<SyncState | undefined> {
  const text = await readFileIfExists(getStateFile(root))
  return text === undefined ? undefined : (JSON.parse(text) as SyncState)
}

export async function writeState(root: string, state: SyncState) {
  await writeFileInFolders(getStateFile(root), JSON.stringify(state))
}

function getStateFile(root: string) {
  return join(root, `.${COMMAND}.json`)
}

/**
 * The local path of a page or file. Throws for paths that a server must not write to: outside of the folder, in a
 * symbolic link, or in hidden folders such as .git, whose files can run programs.
 */
export async function getLocalPath(root: string, serverPath: string) {
  let path = root
  for (const name of serverPath.split('/')) {
    if (!isAllowedName(name)) throw new Error(`the server sent a path that isn't allowed: ${serverPath}`)
    path = join(path, name)
    const isLink = (await lstat(path).catch(() => undefined))?.isSymbolicLink()
    if (isLink) throw new Error(`${path} is a symbolic link and can't be overwritten`)
  }
  return path
}

function isAllowedName(name: string) {
  if (name === '' || name.includes('\\') || isIgnoredName(name.toLowerCase())) return false
  // Windows has streams, such as a.md:b, and a second name for some files: .git is also GIT~1.
  return process.platform !== 'win32' || !/:|^[^.]{1,6}~\d+(\.[^.]{0,3})?$/.test(name)
}
