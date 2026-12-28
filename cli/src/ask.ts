import { createInterface } from 'node:readline/promises'
import { Writable } from 'node:stream'

/** Reads a line without echoing it. */
export async function askForSecret() {
  const nowhere = new Writable({ write: (_chunk, _encoding, done) => done() })
  return ask('', nowhere)
}

export async function askYesOrNo(question: string) {
  const answer = await ask(`${question} [y/N] `, process.stdout)
  return ['y', 'yes'].includes(answer.toLowerCase())
}

async function ask(question: string, output: Writable) {
  const reader = createInterface({ input: process.stdin, output, terminal: process.stdin.isTTY })
  reader.on('SIGINT', () => process.exit(1)) // the reader intercepts Ctrl+C
  const answer = await reader.question(question)
  reader.close()
  return answer.trim()
}
