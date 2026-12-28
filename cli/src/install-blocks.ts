import { rm } from 'node:fs/promises'
import { getInstalledBlocksFolder } from './blocks'
import { fetchFromServer } from './fetch-from-server'
import { writeFileInFolders } from './files'
import { getLocalPath } from './localsync/state'

export interface BlockFile {
  /** Such as timeline/block.js. */
  path: string
  content: Uint8Array
}

/** Gets all files before one is written, so that a lost connection leaves no half of a block. */
export async function downloadBlocks(server: string): Promise<BlockFile[]> {
  const paths = JSON.parse((await download(`${server}/api/blocks`)).toString()) as string[]
  return Promise.all(paths.map(async (path) => {
    const address = path.split('/').map(encodeURIComponent).join('/')
    return { path, content: await download(`${server}/api/blocks/${address}`) }
  }))
}

export function getBlockNames(files: BlockFile[]) {
  return [...new Set(files.map(({ path }) => path.split('/')[0]!))]
}

/** Replaces the blocks of the same names. */
export async function installBlocks(files: BlockFile[]) {
  const folder = getInstalledBlocksFolder()
  const targets = await Promise.all(files.map(async ({ path, content }) => ({ file: await getLocalPath(folder, path), content })))
  const replacedFolders = await Promise.all(getBlockNames(files).map((name) => getLocalPath(folder, name)))
  for (const replacedFolder of replacedFolders) await rm(replacedFolder, { recursive: true, force: true })
  for (const { file, content } of targets) await writeFileInFolders(file, content)
}

async function download(address: string) {
  const response = await fetchFromServer(address)
  if (!response.ok) throw new Error(`${address} returned ${response.status} ${response.statusText}`)
  return Buffer.from(await response.arrayBuffer())
}
