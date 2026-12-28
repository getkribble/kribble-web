import { readFile } from 'node:fs/promises'
import { createServer } from 'node:http'
import type { AddressInfo } from 'node:net'
import { join } from 'node:path'
import { PassThrough, Readable } from 'node:stream'
import { text as readText } from 'node:stream/consumers'
import { prepareSite } from '@kribble/engine/site'
import { expect, onTestFinished, test } from 'vitest'
import { serveDocs } from '../../src/mcp/docs-server'
import { createTempFolder } from '../temp-folder'

/** Returns the address of the site. */
async function publish(pages: Record<string, string>) {
  const source = await createTempFolder(pages)
  const target = await createTempFolder()
  await prepareSite(source, target, { hasCustomTheme: false })

  const server = createServer(async (request, response) => {
    try {
      response.end(await readFile(join(target, 'public', request.url!)))
    } catch {
      response.writeHead(404).end()
    }
  })
  await new Promise<void>((resolve) => server.listen(0, '127.0.0.1', resolve))
  onTestFinished(() => void server.close())
  return `http://127.0.0.1:${(server.address() as AddressInfo).port}`
}

interface Answer {
  id: number
  result?: Record<string, unknown> & { content: { text: string }[] }
  error?: { message: string }
}

async function ask(address: string, ...requests: object[]) {
  const input = Readable.from(requests.map((request, id) => JSON.stringify({ jsonrpc: '2.0', id, ...request }) + '\n'))
  const output = new PassThrough()
  await serveDocs(address, input, output)
  output.end()
  const lines = (await readText(output)).trim().split('\n')
  return lines.map((line) => JSON.parse(line) as Answer)
}

async function callTool(address: string, name: string, args: object = {}) {
  const [answer] = await ask(address, { method: 'tools/call', params: { name, arguments: args } })
  const { content, isError = false } = answer!.result!
  return { text: content[0]!.text, isError }
}

const PAGES = {
  'site.json': '{"title":"Docs","description":"All about quests","languages":{"":"English","hu":"Magyar"}}',
  'index.md': '# Home\n\nStart with the [setup](guides/setup.md).',
  'guides/setup.md': '# Setup\n\nPut the file in a folder.\n\n## Rewards\n\nA reward needs a `reward-id` and a chance.',
  'guides/other.md': '# Other\n\nHas no reward.',
  'hu/index.md': '# Kezdőlap',
}

test('says what the docs are about, and which tools there are', async () => {
  const address = await publish(PAGES)
  const [start, tools, unknown] = await ask(
    address,
    { method: 'initialize', params: { protocolVersion: '2025-06-18' } },
    { method: 'notifications/initialized', id: undefined },
    { method: 'tools/list' },
    { method: 'something/else' },
  )
  expect(start!.result).toMatchObject({ protocolVersion: '2025-06-18' })
  expect(start!.result!.instructions).toContain('Documentation of Docs')
  expect(tools!.result!.tools).toMatchObject([{ name: 'search_docs' }, { name: 'read_page' }, { name: 'list_pages' }])
  expect(unknown!.error!.message).toContain('something/else')
})

test('lists the pages of a language', async () => {
  const address = await publish(PAGES)
  const { text } = await callTool(address, 'list_pages')
  expect(text).toContain('Other languages: hu')
  expect(text).toContain('- guides/setup.md — Setup [')
  expect(text).not.toContain('Kezdőlap')
  expect((await callTool(address, 'list_pages', { language: 'hu' })).text).toContain('- hu/index.md — Kezdőlap')
  expect((await callTool(address, 'list_pages', { language: 'de' })).isError).toBe(true)
})

test('finds pages with every word first, and shows the paragraph', async () => {
  const address = await publish(PAGES)
  const { text } = await callTool(address, 'search_docs', { query: 'Reward chance' })
  expect(text.match(/^- \S+/gm)).toEqual(['- guides/setup.md', '- guides/other.md'])
  expect(text).toContain('> A reward needs a `reward-id` and a chance.')
  expect((await callTool(address, 'search_docs', { query: 'zebra' })).text).toContain('Nothing has "zebra"')
})

test.each(['guides/setup.md', '/guides/setup', 'setup', '#rewards'])('reads a page by %s', async (name) => {
  const address = await publish(PAGES)
  const page = name.startsWith('#') ? `${address}/guides/setup${name}` : name
  const { text } = await callTool(address, 'read_page', { page })
  expect(text).toMatch(/^# Setup\n/)
  expect(text).toContain(`Source: ${address}/guides/setup`)
})

test('says when there are no docs or no such page', async () => {
  const address = await publish(PAGES)
  expect(await callTool(address, 'read_page', { page: 'gone' })).toMatchObject({ isError: true })
  const { text, isError } = await callTool(address + '/elsewhere', 'list_pages')
  expect(isError).toBe(true)
  expect(text).toContain('no public docs at')
})
