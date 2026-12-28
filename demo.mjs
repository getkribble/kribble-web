// Starts a demo: a database, the server on http://localhost:5080, and a space with docs. Build first: node build.mjs
//
//   node demo.mjs
//   node demo.mjs --network    also for other devices on the same network, such as a phone
//
// It has a git repository to connect a folder to. For another one, set GitHosts__0__Address and the
// other settings in docs/git-hosts.md as environment variables.
//
// The data is kept. `docker compose down -v` deletes it.
import { execFileSync, spawn } from 'node:child_process'
import { cpSync, existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync } from 'node:fs'
import { networkInterfaces, tmpdir } from 'node:os'
import { join } from 'node:path'
import { setTimeout as wait } from 'node:timers/promises'
import { pathToFileURL } from 'node:url'

const PORT = 5080
const ADDRESS = `http://localhost:${PORT}`
const RETRY_DELAY_MS = 200
const MAX_TRIES = 150

// Only used by the demo.
const demoUser = { name: 'Demo', email: 'demo@example.com', password: 'demo-password' }

const isForNetwork = process.argv.includes('--network')
const root = import.meta.dirname
const { command } = readJson('product.json')
const engine = join(root, 'dist/engine/bin/engine.mjs')
const docFolders = ['docs', '../kribble-engine/docs', '../kribble-blocks/docs', '../kribble-diagrams/docs']
  .map((folder) => join(root, folder))
  .filter((folder) => existsSync(folder))
const repositoriesFolder = join(root, 'dist/demo-repositories')

execFileSync('docker', ['compose', 'up', '-d', '--wait'], { cwd: root, stdio: 'inherit' })
if (!existsSync(repositoriesFolder)) addRepository()
startServer()
await waitForServer()

const response = await fetch(`${ADDRESS}/api/me`)
const { isNew } = await response.json()
if (isNew) await addDocs()

console.log(`\nA repository to connect: ${pathToFileURL(repositoriesFolder)}/example, and a clone of it in ${repositoriesFolder}`)
if (isForNetwork) console.log('\nFor other devices, one of these:', ...getNetworkAddresses())
console.log(`\n${ADDRESS}  as ${demoUser.email} with the password ${demoUser.password}\nPress Ctrl+C to stop.\n`)

function readJson(path) {
  return JSON.parse(readFileSync(join(root, path), 'utf8'))
}

function startServer() {
  const { Database } = readJson('server/Server/appsettings.Development.json')
  const server = spawn('dotnet', ['Server.dll'], {
    cwd: join(root, 'dist/server'),
    stdio: 'inherit',
    env: {
      GitHosts__0__Address: pathToFileURL(repositoriesFolder).href,
      GitHosts__0__Teams__0: '*',
      ...process.env,
      ASPNETCORE_URLS: isForNetwork ? `http://0.0.0.0:${PORT}` : ADDRESS,
      Database,
      Data: join(root, 'dist/demo-data'),
      Engine: engine,
      Generators__0__Name: 'VitePress',
      Generators__0__Folder: join(root, 'generators/vitepress'),
      NodeProgram: process.execPath,
    },
  })
  server.on('exit', (code) => process.exit(code ?? 0))
}

function addRepository() {
  mkdirSync(repositoriesFolder)
  const clone = join(repositoriesFolder, 'example-clone')
  runGit(repositoriesFolder, 'init', '--bare', '--initial-branch=main', 'example.git')
  runGit(join(repositoriesFolder, 'example.git'), 'config', 'uploadpack.allowFilter', 'true')
  runGit(join(repositoriesFolder, 'example.git'), 'config', 'uploadpack.allowAnySHA1InWant', 'true')
  runGit(repositoriesFolder, 'clone', '--quiet', '--config', 'core.autocrlf=false', 'example.git', clone)
  copyDocs(join(clone, 'docs'))
  runGit(clone, 'add', '--all')
  runGit(clone, '-c', 'user.name=Demo', '-c', 'user.email=demo@example.com', 'commit', '--quiet', '--message', 'Add the docs')
  runGit(clone, 'push', '--quiet', 'origin', 'HEAD:main')
}

function copyDocs(target) {
  for (const folder of docFolders) cpSync(folder, target, { recursive: true })
}

function runGit(folder, ...args) {
  execFileSync('git', args, { cwd: folder, stdio: ['ignore', 'ignore', 'inherit'] })
}

async function waitForServer() {
  for (let i = 0; i < MAX_TRIES; i++) {
    if (await isServerUp()) return
    await wait(RETRY_DELAY_MS)
  }
  throw new Error('The server did not start.')
}

async function isServerUp() {
  try {
    const response = await fetch(`${ADDRESS}/health`)
    return response.ok
  } catch {
    return false
  }
}

async function addDocs() {
  const registration = await post('/accounts', demoUser)
  const cookies = registration.headers.getSetCookie().map((cookie) => cookie.split(';')[0])
  const session = cookies.join('; ')

  await post('/spaces', { name: 'Docs', slug: 'docs', team: 'team' }, session)
  const tokenResponse = await post('/tokens', { name: 'demo.mjs', canWrite: true, days: 1 }, session)
  const { token } = await tokenResponse.json()

  const folder = mkdtempSync(join(tmpdir(), 'demo-'))
  runCli(['pull', ADDRESS, 'docs', folder], token)
  copyDocs(folder)
  runCli(['push', folder], token)
  rmSync(folder, { recursive: true })
}

function post(path, body, session = '') {
  return fetch(`${ADDRESS}/api${path}`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', cookie: session },
    body: JSON.stringify(body),
  })
}

function runCli(args, token) {
  const tokenVariable = `${command.toUpperCase()}_TOKEN`
  execFileSync(process.execPath, [engine, ...args], { stdio: 'inherit', env: { ...process.env, [tokenVariable]: token } })
}

function getNetworkAddresses() {
  const interfaces = Object.values(networkInterfaces()).flat()
  const external = interfaces.filter(({ family, internal }) => family === 'IPv4' && !internal)
  return external.map(({ address }) => `http://${address}:${PORT}`)
}
