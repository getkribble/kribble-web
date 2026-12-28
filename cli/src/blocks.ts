import { existsSync } from 'node:fs'
import { BLOCKS } from '@kribble/blocks'
import { addBlocks } from '@kribble/engine'
import { addBlocksFromFolder } from '@kribble/engine/added-blocks'
import { getHomePath } from './home-folder'
import { getEnvironmentVariable } from './product'

addBlocks(BLOCKS)

export async function loadAddedBlocks() {
  const folder = findAddedBlocksFolder()
  if (folder) await addBlocksFromFolder(folder)
}

/**
 * The folder in the environment comes first. The server always sets it for its engine, and leaves it empty when it
 * has no added blocks: it must not have those that somebody installed for themselves.
 */
export function findAddedBlocksFolder() {
  const folder = process.env[getEnvironmentVariable('BLOCKS')]
  if (folder !== undefined) return folder || undefined

  const installedFolder = getInstalledBlocksFolder()
  return existsSync(installedFolder) ? installedFolder : undefined
}

export function getInstalledBlocksFolder() {
  return getHomePath('blocks')
}
