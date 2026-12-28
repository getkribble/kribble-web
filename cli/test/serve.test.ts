import { readFile } from 'node:fs/promises'
import { join } from 'node:path'
import { PassThrough } from 'node:stream'
import { text } from 'node:stream/consumers'
import { expect, test } from 'vitest'
import { serve } from '../src/serve'
import { createTempFolder } from './temp-folder'

interface Answer {
  id: number
  result?: unknown
  error?: string
}

/** The first request has the id 0. Returns the answers in the order of the requests. */
async function ask(...requests: { method: string; params?: unknown }[]) {
  const input = new PassThrough()
  const output = new PassThrough()
  requests.forEach((request, id) => input.write(JSON.stringify({ id, ...request }) + '\n'))
  input.end()
  await serve(input, output)
  output.end()
  const lines = (await text(output)).trimEnd().split('\n')
  return lines.map((line) => JSON.parse(line) as Answer).sort((a, b) => a.id - b.id)
}

test('answers each request with its own id', async () => {
  const [info, relinked, imported] = await ask(
    { method: 'info', params: { path: 'a.md', text: '# Ő\u2028ű\n\n[b](b.md)\n\n:::details D' } },
    {
      method: 'relink',
      params: { moves: { 'b.md': 'c/b.md' }, pages: [{ path: 'a.md', text: '[b](b.md)' }, { path: 'd.md', text: 'x' }] },
    },
    { method: 'prepareImport', params: { pages: [{ path: 'a b.md', text: 'Text' }], files: [] } },
  )
  expect(info!.result).toMatchObject({ title: 'Ő\u2028ű', problems: [{ line: 5 }] })
  expect(relinked!.result).toEqual([{ path: 'a.md', text: '[b](c/b.md)' }])
  expect(imported!.result).toMatchObject({ pages: [{ text: expect.stringContaining('# a b') as string }] })
})

test('merges two changes of a page, or answers null when they are in conflict', async () => {
  const base = 'One\n\nTwo\n\nThree\n'
  const [merged, clash] = await ask(
    { method: 'merge', params: { base, mine: base.replace('One', '1'), theirs: base.replace('Three', '3') } },
    { method: 'merge', params: { base, mine: base.replace('One', '1'), theirs: base.replace('One', 'I') } },
  )
  expect(merged!.result).toBe('1\n\nTwo\n\n3\n')
  expect(clash!.result).toBeNull()
})

test('a request that fails says why, and the next ones still work', async () => {
  const [unknown, inherited, notWord, info] = await ask(
    { method: 'nothing' },
    { method: 'toString' },
    { method: 'getTemplateFields', params: { template: 'aGVsbG8=' } },
    { method: 'info', params: { path: 'a.md', text: '' } },
  )
  expect(unknown!.error).toBe('there is no method nothing')
  expect(inherited!.error).toBe('there is no method toString')
  expect(notWord!.error).toContain("isn't a Word document")
  expect(info!.result).toMatchObject({ title: 'a' })
})

test('writes sites and Word documents, with pictures from the folder only', async () => {
  const root = await createTempFolder({
    'site/a.md': '# A\n\n```ts\nconst a = 1\n```\n\n![inside](_assets/x.svg) ![outside](../secret.svg)',
    'site/_assets/x.svg': '<svg xmlns="http://www.w3.org/2000/svg" width="4" height="4"/>',
    'site/_site/theme.css': 'x',
    'secret.svg': '<svg xmlns="http://www.w3.org/2000/svg" width="4" height="4"/>',
  })
  const documentFile = join(root, 'a.docx')
  const answers = await ask(
    { method: 'prepareSite', params: { source: join(root, 'site'), target: join(root, 'out') } },
    {
      method: 'exportPage',
      params: { root: join(root, 'site'), pageFile: join(root, 'site/a.md'), documentFile, fields: {} },
    },
    { method: 'getBuiltInTemplate' },
  )
  expect(answers.map(({ error }) => error)).toEqual([undefined, undefined, undefined])
  expect(await readFile(join(root, 'out/pages/a.html'), 'utf8')).toContain('<span class="code-keyword">const</span>')
  expect((await readFile(join(root, 'out/public/_previews/a.png'))).subarray(1, 4).toString()).toBe('PNG')
  await expect(readFile(join(root, 'out/custom/theme.css'))).rejects.toThrow()
  const document = (await readFile(documentFile)).toString('latin1')
  expect(document).toContain('word/media/page1.svg')
  expect(document).not.toContain('word/media/page2')
  expect(answers[2]!.result).toMatch(/^UEs/) // PK, the start of a zip, in base64
})
