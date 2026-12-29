// The top of a space is the empty path.

import type { PageLocation } from './engine'

const MAX_FILE_NAME_LENGTH = 100

export function getFolder(path: string) {
  return path.includes('/') ? path.slice(0, path.lastIndexOf('/')) : ''
}

export function getFileName(path: string) {
  return path.slice(path.lastIndexOf('/') + 1)
}

/** Also true for the folder itself. The empty path contains everything. */
export function isInFolder(path: string, folder: string) {
  return folder === '' || path === folder || path.startsWith(`${folder}/`)
}

export function joinPath(folder: string, name: string) {
  return folder ? `${folder}/${name}` : name
}

export function getRelativePath(from: string, to: string) {
  const fromFolders = from.split('/').slice(0, -1)
  const toParts = to.split('/')
  const toFolderCount = toParts.length - 1

  let shared = 0
  while (shared < fromFolders.length && shared < toFolderCount && fromFolders[shared] === toParts[shared]) shared++

  return '../'.repeat(fromFolders.length - shared) + toParts.slice(shared).join('/')
}

/** Removes characters that file systems and links don't allow. */
export function toFileName(title: string) {
  const name = title
    .replace(/[\\/:*?"<>|#%\s]+/g, ' ')
    .trim()
    .slice(0, MAX_FILE_NAME_LENGTH)
    .trim()
    .replace(/^\.+|\.+$/g, '')
  return name || 'Untitled'
}

/** Escapes a path for an address, but keeps its slashes. */
export function escapePath(path: string) {
  return path.split('/').map((part) => encodeURIComponent(part)).join('/')
}

/**
 * A page's address has no .md. A folder's address ends in a slash, and is also the address of its own
 * page. Only an open space knows which pages those are. Elsewhere, README.md has its own address, which
 * PageScreen replaces.
 */
export function getPageAddress(space: string, path: string, isFolderPage = getFileName(path) === 'index.md') {
  return `/s/${space}/${escapePath(getAddressPath(path, isFolderPage))}`
}

/** The end of the address of a page or folder, not escaped. */
export function getAddressPath(path: string, isFolderPage: boolean) {
  const isFolder = !path.endsWith('.md')
  if (!isFolder && !isFolderPage) return path.slice(0, -'.md'.length)

  const folder = isFolder ? path : getFolder(path)
  return folder ? `${folder}/` : ''
}

export function getPageLocation(space: string, path: string): PageLocation {
  return { path, pagesAddress: `/s/${space}/`, filesAddress: `/api/spaces/${space}/files/` }
}

/** Puts an address with spaces or brackets in <>. */
export function toLinkAddress(address: string) {
  return /[\s()]/.test(address) ? `<${address}>` : address
}
