import { PassThrough } from 'node:stream'
import { expect, test } from 'vitest'
import { readLines } from '../src/read-lines'

async function collect(...chunks: string[]) {
  const input = new PassThrough()
  for (const chunk of chunks) input.write(chunk)
  input.end()
  const lines: string[] = []
  for await (const line of readLines(input)) lines.push(line)
  return lines
}

test('lines can start and end anywhere in a chunk', async () => {
  expect(await collect('a', 'b\nc\n\nd', '\n', 'e\u2028f\n', 'unfinished')).toEqual(['ab', 'c', '', 'd', 'e\u2028f'])
})

test('a line of many megabytes is read quickly', async () => {
  const start = performance.now()
  const [line] = await collect(...Array<string>(2000).fill('x'.repeat(50_000)), '\n')
  expect(line).toHaveLength(100_000_000)
  expect(performance.now() - start).toBeLessThan(2000)
})
