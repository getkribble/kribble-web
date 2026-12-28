import { existsSync, realpathSync } from 'node:fs'
import { readdir } from 'node:fs/promises'
import { homedir } from 'node:os'
import { join } from 'node:path'
import { readFileIfExists, writeFileInFolders } from '../files'
import { findProgram, runProgram } from '../find-program'
import { COMMAND, PACKAGE_NAME } from '../product'

export interface AiApp {
  /** Such as claude-desktop. */
  id: string
  name: string
  isInstalled: () => Promise<boolean>
  /** Adds an MCP server that the app starts with this command, or replaces the one it has. */
  addServer: (command: string[]) => Promise<void>
  removeServer: () => Promise<void>
}

/** The part of Claude Desktop's settings that is used here. */
interface ClaudeDesktopSettings {
  mcpServers?: Record<string, { command: string; args: string[] }>
}

/** The name of the MCP server in the apps. */
const SERVER_NAME = COMMAND

export const AI_APPS: AiApp[] = [
  {
    id: 'claude-desktop',
    name: 'Claude Desktop',
    isInstalled: async () => (await findClaudeDesktopFolders()).length > 0,
    addServer: ([command, ...args]) =>
      changeClaudeDesktopSettings((settings) => {
        settings.mcpServers = { ...settings.mcpServers, [SERVER_NAME]: { command: command!, args } }
      }),
    removeServer: () => changeClaudeDesktopSettings((settings) => delete settings.mcpServers?.[SERVER_NAME]),
  },
  createAppWithCommand('claude-code', 'Claude Code', 'claude', ['--scope', 'user']),
  createAppWithCommand('codex', 'Codex', 'codex', []),
]

/** The folders where `npx` and `pnpm dlx` keep a package for a while. */
const TEMPORARY_PACKAGE = /[\\/](_npx|dlx)[\\/]/

/**
 * The command that starts the bridge to the server. Apps don't have the PATH of a terminal, so it has full paths. They
 * are the real ones, because fnm makes links for each terminal and deletes them later.
 */
export function getBridgeCommand(profileName?: string) {
  const [node, program] = [process.execPath, process.argv[1]!].map((path) => realpathSync(path)) as [string, string]
  if (TEMPORARY_PACKAGE.test(program)) {
    throw new Error(`the apps need an installed ${COMMAND}; run first: npm install -g ${PACKAGE_NAME}`)
  }
  return [node, program, 'mcp', 'serve', ...(profileName === undefined ? [] : ['--profile', profileName])]
}

/** An app that changes its own settings, with the command `mcp add`. */
function createAppWithCommand(id: string, name: string, programName: string, options: string[]): AiApp {
  const run = async (action: string, ...args: string[]) => {
    const program = findProgram(programName)
    if (!program) throw new Error(`there is no command ${programName}`)
    await runProgram(program, ['mcp', action, ...options, SERVER_NAME, ...args])
  }
  return {
    id,
    name,
    isInstalled: async () => findProgram(programName) !== undefined,
    addServer: async (command) => {
      await run('remove').catch(() => undefined) // fails when there is none to replace
      await run('add', '--', ...command)
    },
    removeServer: () => run('remove'),
  }
}

async function changeClaudeDesktopSettings(change: (settings: ClaudeDesktopSettings) => void) {
  for (const folder of await findClaudeDesktopFolders()) {
    const file = join(folder, 'claude_desktop_config.json')
    const settings = parseSettings(file, (await readFileIfExists(file)) || '{}')
    change(settings)
    await writeFileInFolders(file, JSON.stringify(settings, null, 2))
  }
}

function parseSettings(file: string, text: string) {
  try {
    return JSON.parse(text) as ClaudeDesktopSettings
  } catch (error) {
    throw new Error(`${file} isn't valid JSON`, { cause: error })
  }
}

/** The folders with the app's settings. Empty when it isn't installed. */
async function findClaudeDesktopFolders() {
  const folder = join(getSettingsFolder(), 'Claude')
  const newerFolders = process.platform === 'win32' ? await findNewerWindowsFolders() : []
  if (newerFolders.length > 0) return newerFolders
  return existsSync(folder) ? [folder] : []
}

/** Newer versions for Windows keep the settings in a subfolder of Claude-Data, and no longer in AppData/Roaming. */
async function findNewerWindowsFolders() {
  const parent = join(process.env.LOCALAPPDATA ?? join(homedir(), 'AppData', 'Local'), 'Claude-Data')
  if (!existsSync(parent)) return []
  const entries = await readdir(parent, { withFileTypes: true })
  return entries.filter((entry) => entry.isDirectory()).map(({ name }) => join(parent, name))
}

function getSettingsFolder() {
  switch (process.platform) {
    case 'win32':
      return process.env.APPDATA ?? join(homedir(), 'AppData', 'Roaming')
    case 'darwin':
      return join(homedir(), 'Library', 'Application Support')
    default:
      return process.env.XDG_CONFIG_HOME ?? join(homedir(), '.config')
  }
}
