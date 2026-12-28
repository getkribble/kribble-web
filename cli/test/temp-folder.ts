import { mkdtemp, rm } from 'node:fs/promises'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { onTestFinished } from 'vitest'
import { writeFileInFolders } from '../src/files'

/** The folder is deleted after the test. */
export async function createTempFolder(files: Record<string, string> = {}) {
  const root = await mkdtemp(join(tmpdir(), 'engine-'))
  onTestFinished(() => rm(root, { recursive: true }))
  for (const [path, text] of Object.entries(files)) await writeFileInFolders(join(root, path), text)
  return root
}
