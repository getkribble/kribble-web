import { createHash } from 'node:crypto'
import { existsSync } from 'node:fs'
import { readFile } from 'node:fs/promises'

/** The same hash as in the server's list of files. */
export async function hashFile(path: string) {
  return createHash('sha256').update(await readFile(path)).digest('hex')
}

export async function hashFileIfExists(path: string) {
  return existsSync(path) ? hashFile(path) : undefined
}
