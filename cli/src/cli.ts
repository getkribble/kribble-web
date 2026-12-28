import { readFile, writeFile } from 'node:fs/promises'
import { basename, join } from 'node:path'
import { parseArgs } from 'node:util'
import { drawPicture, loadCodeLanguages, parsePage, renderHtml } from '@kribble/engine'
import { readBuiltInTemplate } from '@kribble/engine/docx'
import { serveEditor } from '@kribble/engine/language-server'
import { checkPageFolder, readPageFolder } from '@kribble/engine/page-folder'
import { PROGRAM_FOLDER } from '@kribble/engine/program-folder'
import { CUSTOM_FOLDER, prepareSite } from '@kribble/engine/site'
import { askForSecret, askYesOrNo } from './ask'
import { findAddedBlocksFolder, getInstalledBlocksFolder, loadAddedBlocks } from './blocks'
import { exportPage } from './export-page'
import { downloadBlocks, getBlockNames, installBlocks } from './install-blocks'
import { list } from './localsync/list'
import { pull } from './localsync/pull'
import { push } from './localsync/push'
import { AI_APPS, type AiApp, getBridgeCommand } from './mcp/ai-apps'
import { serveDocs } from './mcp/docs-server'
import { serveBridge } from './mcp/server-bridge'
import { COMMAND, getEnvironmentVariable, PRODUCT_NAME, VERSION } from './product'
import {
  findLogin,
  getServerAddress,
  getServerOfProfile,
  listProfiles,
  login,
  logout,
  useProfile,
} from './profiles'
import { serve } from './serve'

const USAGE = `${PRODUCT_NAME} ${VERSION}

  ${COMMAND} check [folder]                 list errors and broken links
  ${COMMAND} render <page.md>               print a page as HTML
  ${COMMAND} draw <file> [--dark]           print a diagram or chart as SVG
  ${COMMAND} site prepare <folder> <out>    create the input of a site generator

  ${COMMAND} export <page.md> <out.docx> [--template <file>] [--field "Name=value"]...
                                        export a page to Word
  ${COMMAND} template <out.docx>            save the default Word template

  ${COMMAND} login <profile> [server]       sign in to a server with an access token
  ${COMMAND} logout <profile>               delete a profile
  ${COMMAND} profile                        list all profiles
  ${COMMAND} profile use <profile>          change the current profile

  ${COMMAND} list <space> [path]            list the folders and pages in a space or folder
  ${COMMAND} pull <space> [folder] [--only <path>]...
                                        download a space, or only some folders and pages
  ${COMMAND} push [folder]                  upload changed pages and files
  ${COMMAND} blocks install [server] [--yes]
                                        install the custom blocks of a server
        --profile <profile> selects a profile for one command.
        ${getEnvironmentVariable('SERVER')} and ${getEnvironmentVariable('TOKEN')} override the profile, for build servers.
        ${getEnvironmentVariable('BLOCKS')} sets the folder of the custom blocks.

  ${COMMAND} mcp install [app]...           connect AI apps to the server: ${AI_APPS.map(({ id }) => id).join(', ')}
  ${COMMAND} mcp uninstall [app]...         disconnect AI apps
  ${COMMAND} mcp serve                      run the MCP server for AI apps
  ${COMMAND} mcp docs <address>             run an MCP server for a published site
  ${COMMAND} lsp                            run the language server for editors
  ${COMMAND} serve                          run the engine for the server, with JSON on standard input and output
`

const PROFILE_OPTION = { profile: { type: 'string' } } as const

/** Returns the exit code. */
export async function runCommand([command = 'help', ...args]: string[]): Promise<number> {
  await loadAddedBlocks()
  switch (command) {
    case 'check':
      return check(args[0] ?? '.')
    case 'render':
      await render(args)
      return 0
    case 'draw':
      await draw(args)
      return 0
    case 'site':
      await runSiteCommand(args)
      return 0
    case 'export':
      await exportToWord(args)
      return 0
    case 'template':
      await writeTemplate(args)
      return 0
    case 'login':
      await saveLogin(args)
      return 0
    case 'logout':
      await removeLogin(args)
      return 0
    case 'profile':
      await runProfileCommand(args)
      return 0
    case 'list':
      await listFolder(args)
      return 0
    case 'pull':
      await pullSpace(args)
      return 0
    case 'push':
      await pushFolder(args)
      return 0
    case 'blocks':
      return installFromServer(args)
    case 'mcp':
      return runMcpCommand(args)
    case 'lsp':
      await serveEditor(process.stdin, process.stdout, {
        // `look` is built by build-page-styles.mjs and rolldown.config.mjs.
        livePageFolders: { look: join(PROGRAM_FOLDER, 'live-page'), addedBlocks: findAddedBlocksFolder() },
      })
      return 0
    case 'serve':
      await serve(process.stdin, process.stdout)
      return 0
    case 'version':
      console.log(VERSION)
      return 0
    case 'help':
    case '-h':
    case '--help':
      console.log(USAGE)
      return 0
  }
  throw new Error(`there is no command "${command}"; try ${COMMAND} help`)
}

async function check(root: string) {
  const folder = await readPageFolder(root, CUSTOM_FOLDER)
  const problems = checkPageFolder(folder)
  for (const { path, line, message } of problems) console.log(`${path}:${line}: ${message}`)
  console.error(`${folder.pages.size} pages, ${problems.length} problems`)
  return problems.length > 0 ? 1 : 0
}

async function render([file]: string[]) {
  if (!file) throw new Error('usage: render <page.md>')
  const page = parsePage(await readFile(file, 'utf8'))
  await loadCodeLanguages(page)
  console.log(renderHtml(page, { path: basename(file) }))
}

async function draw(args: string[]) {
  const { values, positionals } = parseArgs({
    args,
    allowPositionals: true,
    options: {
      /** chart, sequence or class; a diagram otherwise. */
      kind: { type: 'string', default: '' },
      dark: { type: 'boolean', default: false },
    },
  })
  const [file] = positionals
  if (!file) throw new Error('usage: draw <file> [--dark]')
  const isChart = values.kind === 'chart' || file.endsWith('.chart')
  const code = { language: isChart ? 'chart' : 'diagram', name: values.kind, text: await readFile(file, 'utf8') }
  console.log(drawPicture(code, values.dark ? 'dark' : 'light').svg)
}

async function runSiteCommand(args: string[]) {
  const { values, positionals } = parseArgs({
    args,
    allowPositionals: true,
    // Ignores the folder's own theme, which is code.
    options: { untrusted: { type: 'boolean', default: false } },
  })
  const [action, source, target] = positionals
  if (action !== 'prepare' || !source || !target) throw new Error('usage: site prepare <folder> <out>')
  await prepareSite(source, target, { hasCustomTheme: !values.untrusted, addedBlocksFolder: findAddedBlocksFolder() })
}

async function exportToWord(args: string[]) {
  const { values, positionals } = parseArgs({
    args,
    allowPositionals: true,
    options: {
      template: { type: 'string' },
      root: { type: 'string', default: '.' },
      field: { type: 'string', multiple: true, default: [] },
    },
  })
  const [pageFile, documentFile] = positionals
  if (!pageFile || !documentFile) throw new Error('usage: export <page.md> <out.docx>')
  const today = new Date().toLocaleDateString('sv') // formats as 2026-10-14
  const fields = Object.fromEntries([['Date', today], ...values.field.map(parseField)]) as Record<string, string>
  await exportPage({ pageFile, documentFile, root: values.root, templateFile: values.template, fields })
}

/** Parses "Name=value". */
function parseField(text: string) {
  const separator = text.indexOf('=')
  if (separator < 0) throw new Error(`--field ${text}: write it as "Name=value"`)
  return [text.slice(0, separator), text.slice(separator + 1)]
}

async function writeTemplate([file]: string[]) {
  if (!file) throw new Error('usage: template <out.docx>')
  await writeFile(file, (await readBuiltInTemplate()).write())
}

async function saveLogin([name, address]: string[]) {
  if (!name || URL.canParse(name)) throw new Error('the name of the profile is missing; usage: login <profile> <server>')
  const server = address ? getServerAddress(address) : await getServerOfProfile(name)
  console.log(`Create an access token at ${server}/account and paste it here. The input is hidden.`)
  const { userName, hasBlocks } = await login({ name, server, token: await askForSecret() })
  console.log(`Signed in as ${userName}. The current profile is now ${name}.`)
  if (hasBlocks) console.log(`This server has custom blocks. To install them, run: ${COMMAND} blocks install`)
}

async function removeLogin([name]: string[]) {
  if (!name) throw new Error('usage: logout <profile>')
  const server = await logout(name)
  console.log(`Profile deleted. The access token is still valid. To revoke it, go to ${server}/account.`)
}

async function runProfileCommand([action, name]: string[]) {
  if (action === undefined) return printProfiles()
  if (action !== 'use' || !name) throw new Error('usage: profile, or profile use <profile>')
  console.log(`The current profile is now ${await useProfile(name)}.`)
}

async function printProfiles() {
  const profiles = await listProfiles()
  if (profiles.length === 0) console.log(`There are no profiles. To add one, run: ${COMMAND} login <profile> <server>`)
  const width = Math.max(...profiles.map(({ name }) => name.length))
  for (const { name, server, isCurrent } of profiles) {
    console.log(`${isCurrent ? '*' : ' '} ${name.padEnd(width)}  ${server}`)
  }
}

async function listFolder(args: string[]) {
  const { values, positionals } = parseArgs({ args, allowPositionals: true, options: PROFILE_OPTION })
  const [space, folder = ''] = positionals
  if (!space) throw new Error('usage: list <space> [path]')
  await list(space, folder, console.log, values.profile)
}

async function pullSpace(args: string[]) {
  const { values, positionals } = parseArgs({
    args,
    allowPositionals: true,
    options: { ...PROFILE_OPTION, only: { type: 'string', multiple: true, default: [] } },
  })
  const [space, root = space] = positionals
  if (!space || !root) throw new Error('usage: pull <space> [folder] [--only <path>]...')
  await pull(space, root, console.log, { onlyPaths: values.only, profileName: values.profile })
}

async function pushFolder(args: string[]) {
  const { values, positionals } = parseArgs({ args, allowPositionals: true, options: PROFILE_OPTION })
  await push(positionals[0] ?? '.', console.log, values.profile)
}

async function installFromServer(args: string[]) {
  const { values, positionals } = parseArgs({
    args,
    allowPositionals: true,
    options: { ...PROFILE_OPTION, yes: { type: 'boolean', default: false } },
  })
  const [action, address] = positionals
  if (action !== 'install') throw new Error('usage: blocks install [server] [--yes]')

  const { server } = address ? { server: getServerAddress(address) } : await findLogin(values.profile)
  const files = await downloadBlocks(server)
  if (files.length === 0) {
    console.log(`${server} has no custom blocks.`)
    return 0
  }

  console.log(`Custom blocks of ${server}: ${getBlockNames(files).join(', ')}`)
  console.log('Blocks contain code that runs with your permissions. Only install blocks from servers that you trust.')
  if (!values.yes) {
    if (!process.stdin.isTTY) throw new Error('the confirmation requires a terminal; use --yes to skip it')
    if (!(await askYesOrNo('Install these blocks?'))) return 1
  }
  await installBlocks(files)
  console.log(`Installed to ${getInstalledBlocksFolder()}. Restart your editor to use them.`)
  return 0
}

async function runMcpCommand(args: string[]) {
  const { values, positionals } = parseArgs({ args, allowPositionals: true, options: PROFILE_OPTION })
  const [action, ...names] = positionals
  switch (action) {
    case 'install':
      return addToApps(await findApps(names), values.profile)
    case 'uninstall':
      return changeApps(await findApps(names), 'disconnected', (app) => app.removeServer())
    case 'serve':
      await serveBridge(process.stdin, process.stdout, values.profile)
      return 0
    case 'docs':
      if (!names[0]) throw new Error('usage: mcp docs <address>')
      await serveDocs(names[0], process.stdin, process.stdout)
      return 0
  }
  throw new Error('usage: mcp install, mcp uninstall, mcp serve, or mcp docs <address>')
}

/** Without ids, all installed apps. */
async function findApps(ids: string[]) {
  const unknownId = ids.find((id) => !AI_APPS.some((app) => app.id === id))
  if (unknownId !== undefined) {
    throw new Error(`unknown app "${unknownId}"; available: ${AI_APPS.map(({ id }) => id).join(', ')}`)
  }
  const apps: AiApp[] = []
  for (const app of AI_APPS) {
    if (ids.length > 0 && !ids.includes(app.id)) continue
    if (await app.isInstalled()) apps.push(app)
    else if (ids.length > 0) throw new Error(`${app.name} isn't installed`)
  }
  if (apps.length === 0) throw new Error(`none of these apps is installed: ${AI_APPS.map(({ name }) => name).join(', ')}`)
  return apps
}

async function addToApps(apps: AiApp[], profileName?: string) {
  const { server } = await findLogin(profileName)
  const command = getBridgeCommand(profileName)
  const exitCode = await changeApps(apps, `connected to ${server}`, (app) => app.addServer(command))
  console.log('Quit the apps completely and open them again.')
  return exitCode
}

/** Returns the exit code. An app that fails doesn't stop the others. */
async function changeApps(apps: AiApp[], outcome: string, change: (app: AiApp) => Promise<void>) {
  let exitCode = 0
  for (const app of apps) {
    try {
      await change(app)
      console.log(`${app.name}: ${outcome}`)
    } catch (error) {
      console.log(`${app.name}: ${(error as Error).message}`)
      exitCode = 1
    }
  }
  return exitCode
}
