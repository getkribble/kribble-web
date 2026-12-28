import { homedir } from 'node:os'
import { join } from 'node:path'
import { COMMAND } from './product'

/** The path of a file in the hidden folder .kribble of the user's home folder. */
export function getHomePath(name: string) {
  return join(homedir(), `.${COMMAND}`, name)
}
