import { PassThrough } from 'node:stream'
import { beforeEach, expect, onTestFinished, test, vi } from 'vitest'
import { serveBridge } from '../../src/mcp/server-bridge'
import { readLines } from '../../src/read-lines'
import { PretendServer, TOKEN } from '../pretend-server'

let server: PretendServer

beforeEach(async () => {
  server = new PretendServer()
  vi.stubEnv('KRIBBLE_SERVER', await server.start())
  vi.stubEnv('KRIBBLE_TOKEN', TOKEN)
  onTestFinished(() => server.stop())
})

/** Starts the bridge. `ask` returns the next answer. */
function startApp() {
  const input = new PassThrough()
  const output = new PassThrough()
  void serveBridge(input, output)
  onTestFinished(() => void input.end())
  const answers = readLines(output)
  const send = (message: object | string) => {
    input.write((typeof message === 'string' ? message : JSON.stringify({ jsonrpc: '2.0', ...message })) + '\n')
  }
  return {
    send,
    async ask(message: object | string) {
      send(message)
      return JSON.parse((await answers.next()).value as string) as unknown
    },
  }
}

test('passes messages on and returns the answers', async () => {
  const app = startApp()
  expect(await app.ask({ id: 1, method: 'initialize' })).toMatchObject({ id: 1, result: { protocolVersion: '2025-11-25' } })
  app.send({ method: 'notifications/initialized' })
  expect(await app.ask({ id: 2, method: 'tools/call', params: { name: 'list_spaces' } })).toEqual({
    id: 2,
    result: { content: [{ type: 'text', text: 'from list_spaces' }] },
  })
  expect(server.mcpHeaders.at(-1)).toMatchObject({
    'mcp-protocol-version': '2025-11-25',
    'mcp-method': 'tools/call',
    'mcp-name': 'list_spaces',
  })
})

test('uses the protocol version that a message names', async () => {
  const _meta = { 'io.modelcontextprotocol/protocolVersion': '2026-07-28' }
  await startApp().ask({ id: 1, method: 'tools/call', params: { name: 'list_spaces', _meta } })
  expect(server.mcpHeaders[0]!['mcp-protocol-version']).toBe('2026-07-28')
})

test('returns errors for the message that caused them', async () => {
  const app = startApp()
  expect(await app.ask({ id: 1, method: 'unknown' })).toMatchObject({ id: 1, error: { message: 'no such method' } })
  expect(await app.ask({ id: 2, method: 'broken' })).toMatchObject({ id: 2, error: { message: expect.stringContaining('502') as string } })
  expect(await app.ask('no JSON')).toMatchObject({ id: null, error: {} })
})

test('an agent can read why a tool does not work, and it works again after a login', async () => {
  const app = startApp()
  const callTool = () => app.ask({ id: 1, method: 'tools/call', params: { name: 'list_spaces' } })
  vi.stubEnv('KRIBBLE_TOKEN', 'an old token')
  expect(await callTool()).toMatchObject({
    id: 1,
    result: { isError: true, content: [{ text: expect.stringContaining('run: kribble login') as string }] },
  })
  vi.stubEnv('KRIBBLE_TOKEN', TOKEN)
  expect(await callTool()).toMatchObject({ result: { content: [{ text: 'from list_spaces' }] } })
})
