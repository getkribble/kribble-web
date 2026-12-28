import { realpathSync } from 'node:fs'
import { chmod } from 'node:fs/promises'
import { dirname, join } from 'node:path'
import { beforeEach, expect, test, vi } from 'vitest'
import { runCommand } from '../../src/cli'
import { readFileIfExists, writeFileInFolders } from '../../src/files'
import { createTempFolder } from '../temp-folder'

const IS_WINDOWS = process.platform === 'win32'
const SETTINGS = { mcpServers: { other: { command: 'other', args: [] } }, preferences: { zoom: 2 } }

const output = vi.spyOn(console, 'log').mockImplementation(() => undefined)
let home = ''
let settingsFile = ''

beforeEach(async () => {
  output.mockClear()
  home = await createTempFolder({ 'my programs/readme': '' })
  for (const variable of ['HOME', 'USERPROFILE', 'APPDATA', 'LOCALAPPDATA', 'XDG_CONFIG_HOME']) vi.stubEnv(variable, home)
  vi.stubEnv('PATH', join(home, 'my programs'))
  vi.stubEnv('KRIBBLE_SERVER', 'https://notes.example.com')
  vi.stubEnv('KRIBBLE_TOKEN', 'a token')
  const folder = process.platform === 'darwin' ? 'Library/Application Support/Claude' : 'Claude'
  settingsFile = join(home, folder, 'claude_desktop_config.json')
})

/** A program that adds its arguments as a line to a file. Returns the file. */
async function addProgram(name: string) {
  const log = join(home, `${name}.txt`)
  const file = join(home, 'my programs', IS_WINDOWS ? `${name}.cmd` : name)
  await writeFileInFolders(file, IS_WINDOWS ? `@echo %*>>"${log}"\r\n` : `#!/bin/sh\necho "$@" >> "${log}"\n`)
  await chmod(file, 0o755)
  return log
}

async function readSettings() {
  return JSON.parse((await readFileIfExists(settingsFile))!) as typeof SETTINGS
}

test('install and uninstall change only their own server in the settings of Claude Desktop', async () => {
  await writeFileInFolders(settingsFile, JSON.stringify(SETTINGS))
  expect(await runCommand(['mcp', 'install'])).toBe(0)
  expect(await readSettings()).toEqual({
    ...SETTINGS,
    mcpServers: {
      ...SETTINGS.mcpServers,
      kribble: { command: realpathSync(process.execPath), args: [realpathSync(process.argv[1]!), 'mcp', 'serve'] },
    },
  })
  expect(await runCommand(['mcp', 'uninstall'])).toBe(0)
  expect(await readSettings()).toEqual(SETTINGS)
})

test("install doesn't add a program that npx has only for a while", async () => {
  await writeFileInFolders(settingsFile, JSON.stringify(SETTINGS))
  const program = join(home, '_npx/1a2b/node_modules/@kribble/cli/bin/engine.mjs')
  await writeFileInFolders(program, '')
  const runningProgram = process.argv[1]!
  process.argv[1] = program
  try {
    await expect(runCommand(['mcp', 'install'])).rejects.toThrow('npm install -g @kribble/cli')
  } finally {
    process.argv[1] = runningProgram
  }
  expect(await readSettings()).toEqual(SETTINGS)
})

test('install creates the settings of Claude Desktop, and leaves invalid ones as they are', async () => {
  await writeFileInFolders(join(dirname(settingsFile), 'other.json'), '')
  expect(await runCommand(['mcp', 'install'])).toBe(0)
  expect(Object.keys((await readSettings()).mcpServers)).toEqual(['kribble'])

  await writeFileInFolders(settingsFile, '{ "mcpServers": ')
  expect(await runCommand(['mcp', 'install'])).toBe(1)
  expect(output.mock.calls.flat().join()).toContain("isn't valid JSON")
  expect(await readFileIfExists(settingsFile)).toBe('{ "mcpServers": ')
})

test.runIf(IS_WINDOWS)('install uses the newer settings folder of Claude Desktop on Windows', async () => {
  const newerFile = join(home, 'Claude-Data/claude_abc/claude_desktop_config.json')
  await writeFileInFolders(settingsFile, JSON.stringify(SETTINGS))
  await writeFileInFolders(newerFile, JSON.stringify(SETTINGS))
  await runCommand(['mcp', 'install'])
  expect(await readSettings()).toEqual(SETTINGS)
  expect(await readFileIfExists(newerFile)).toContain('"kribble"')
})

test('install uses the commands of Claude Code and Codex', async () => {
  const [claudeLog, codexLog] = [await addProgram('claude'), await addProgram('codex')]
  await runCommand(['mcp', 'install', 'claude-code'])
  expect(await readFileIfExists(codexLog)).toBeUndefined()
  await runCommand(['mcp', 'install'])
  await runCommand(['mcp', 'uninstall', 'codex'])

  const lines = (await readFileIfExists(claudeLog))!.replaceAll('"', '').trim().split(/\r?\n/)
  expect(lines).toHaveLength(4)
  expect(lines[0]).toBe('mcp remove --scope user kribble')
  expect(lines[1]).toMatch(/^mcp add --scope user kribble -- .+ mcp serve$/)
  expect((await readFileIfExists(codexLog))!.replaceAll('"', '')).toMatch(/mcp remove kribble\s*$/)
})

test('says when no app is there', async () => {
  await expect(runCommand(['mcp', 'install'])).rejects.toThrow('none of these apps is installed')
  await expect(runCommand(['mcp', 'install', 'codex'])).rejects.toThrow("Codex isn't installed")
  await expect(runCommand(['mcp', 'install', 'word'])).rejects.toThrow('available: claude-desktop, claude-code, codex')
})
