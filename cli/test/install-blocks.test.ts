import { existsSync } from 'node:fs'
import { join } from 'node:path'
import { beforeEach, expect, onTestFinished, test, vi } from 'vitest'
import { findAddedBlocksFolder } from '../src/blocks'
import { runCommand } from '../src/cli'
import { installBlocks } from '../src/install-blocks'
import { PretendServer } from './pretend-server'
import { createTempFolder } from './temp-folder'

const PRICE = "import { unit } from './unit.js'\nexport default { kind: 'text', name: 'price', toHtml: ({ text }) => text.trim() + unit }"

const output = vi.spyOn(console, 'log').mockImplementation(() => undefined)
let home = ''

beforeEach(async () => {
  output.mockClear()
  home = await createTempFolder({ '.kribble/blocks/price/old.js': '', '.kribble/blocks/mine/block.js': 'export default {}' })
  vi.stubEnv('HOME', home)
  vi.stubEnv('USERPROFILE', home) // Windows
  vi.stubEnv('KRIBBLE_BLOCKS', undefined)
})

async function startServer(blockFiles: Record<string, string>) {
  const server = new PretendServer()
  onTestFinished(() => server.stop())
  for (const [path, content] of Object.entries(blockFiles)) server.blockFiles.set(path, content)
  return server.start()
}

test('the blocks of a server work here after they are installed', async () => {
  const errors = vi.spyOn(console, 'error').mockImplementation(() => undefined)
  const server = await startServer({ 'price/block.js': PRICE, 'price/unit.js': "export const unit = ' Ft'" })
  await expect(runCommand(['blocks', 'install', server])).rejects.toThrow('--yes')
  expect(existsSync(join(home, '.kribble/blocks/price/block.js'))).toBe(false)

  expect(await runCommand(['blocks', 'install', server, '--yes'])).toBe(0)
  expect(output.mock.calls.flat().join('\n')).toContain(': price')
  expect(existsSync(join(home, '.kribble/blocks/price/old.js'))).toBe(false)
  expect(existsSync(join(home, '.kribble/blocks/mine/block.js'))).toBe(true)

  output.mockClear()
  await runCommand(['render', join(await createTempFolder({ 'a.md': '```price\n1200\n```' }), 'a.md')])
  expect(output).toHaveBeenCalledWith('1200 Ft')
  errors.mockRestore()
})

test.each(['../../.bashrc', './block.js', 'price/../../x.js'])('a server can only write into the folders of its blocks: %s', async (path) => {
  const content = Buffer.from('evil')
  await expect(installBlocks([{ path: 'price/block.js', content }, { path, content }])).rejects.toThrow("isn't allowed")
  expect(existsSync(join(home, '.kribble/blocks/price/block.js'))).toBe(false)
  expect(existsSync(join(home, '.kribble/blocks/price/old.js'))).toBe(true)
  expect(existsSync(join(home, '.kribble/blocks/mine/block.js'))).toBe(true)
})

test('the environment decides about the folder before the home folder does', () => {
  expect(findAddedBlocksFolder()).toBe(join(home, '.kribble/blocks'))
  vi.stubEnv('KRIBBLE_BLOCKS', 'other')
  expect(findAddedBlocksFolder()).toBe('other')
  vi.stubEnv('KRIBBLE_BLOCKS', '')
  expect(findAddedBlocksFolder()).toBeUndefined()
})
