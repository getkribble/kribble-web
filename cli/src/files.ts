import { mkdir, readFile, writeFile } from 'node:fs/promises'
import { dirname } from 'node:path'

export async function readFileIfExists(path: string) {
  try {
    return await readFile(path, 'utf8')
  } catch (error) {
    if ((error as NodeJS.ErrnoException).code === 'ENOENT') return undefined
    throw error
  }
}

/** Creates missing folders too. `mode` is the chmod mode of a new file. */
export async function writeFileInFolders(path: string, content: string | Uint8Array, mode?: number) {
  await mkdir(dirname(path), { recursive: true })
  await writeFile(path, content, { mode })
}
