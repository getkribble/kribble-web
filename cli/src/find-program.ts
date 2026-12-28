import { exec, execFile } from 'node:child_process'
import { existsSync } from 'node:fs'
import { delimiter, join } from 'node:path'
import { promisify } from 'node:util'

/** The path of a program that a terminal would find by its name. */
export function findProgram(name: string) {
  const extensions = process.platform === 'win32' ? ['.exe', '.cmd'] : ['']
  const folders = (process.env.PATH ?? '').split(delimiter).filter((folder) => folder !== '')
  return folders.flatMap((folder) => extensions.map((extension) => join(folder, name + extension))).find(existsSync)
}

export async function runProgram(program: string, args: string[]) {
  const needsShell = program.endsWith('.cmd')
  if (!needsShell) await promisify(execFile)(program, args)
  else await promisify(exec)([program, ...args].map((text) => `"${text}"`).join(' '))
}
