import type { Readable } from 'node:stream'

/** Node's readline also breaks lines at characters that can be in the text of a page. */
export async function* readLines(input: Readable) {
  input.setEncoding('utf8')
  let unfinished: string[] = []
  for await (const chunk of input) {
    const [end, ...lines] = (chunk as string).split('\n')
    unfinished.push(end!)
    if (lines.length === 0) continue
    yield unfinished.join('')
    unfinished = [lines.pop()!]
    yield* lines
  }
}
