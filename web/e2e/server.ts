import { type ChildProcess, execFileSync, spawn } from 'node:child_process'
import { mkdirSync, mkdtempSync, rmSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join, resolve } from 'node:path'
import { setTimeout as wait } from 'node:timers/promises'
import { pathToFileURL } from 'node:url'

const ADDRESS = 'http://localhost:5091'
const RETRY_DELAY_MS = 100
const MAX_DATABASE_TRIES = 100
const MAX_SERVER_TRIES = 150

export const admin = { name: 'Admin', email: 'admin@example.com', password: 'only for these tests' }

/** Playwright's global setup. The returned function runs after the tests. */
export default async function start() {
  const container = startDatabase()
  const dataFolder = mkdtempSync(join(tmpdir(), 'e2e-'))
  // Inherited by the processes of the tests.
  process.env.GIT_HOST_FOLDER = join(dataFolder, 'git-host')
  mkdirSync(process.env.GIT_HOST_FOLDER)
  let server: ChildProcess | undefined
  let log = ''

  function stop() {
    server?.kill()
    runDocker('stop', '-t', '1', container)
    rmSync(dataFolder, { recursive: true, force: true, maxRetries: 5 })
  }

  try {
    await waitForDatabase(container)
    server = startServer(container, dataFolder)
    server.stdout!.on('data', (text) => (log += text))
    server.stderr!.on('data', (text) => (log += text))
    await waitForServer()
    await registerAdmin()
  } catch (error) {
    stop()
    throw new Error(`The server did not start:\n${log}`, { cause: error })
  }

  return () => {
    const hasErrors = /^(fail|crit):/m.test(log)
    if (hasErrors) console.log(log)
    stop()
  }
}

function runDocker(...args: string[]) {
  return execFileSync('docker', args, { encoding: 'utf8' }).trim()
}

/** Returns the id of the container. Without fsync it is faster, but not safe against power cuts. */
function startDatabase() {
  const containerOptions = ['-d', '--rm', '-p', '127.0.0.1:0:5432', '-e', 'POSTGRES_PASSWORD=test']
  const postgresOptions = ['-c', 'fsync=off']
  return runDocker('run', ...containerOptions, 'postgres:16-alpine', ...postgresOptions)
}

async function waitForDatabase(container: string) {
  for (let i = 0; ; i++) {
    try {
      // Postgres listens on its socket before the network, which the server uses.
      runDocker('exec', container, 'pg_isready', '-h', '127.0.0.1', '-U', 'postgres')
      return
    } catch (error) {
      if (i >= MAX_DATABASE_TRIES) throw error
    }
    await wait(RETRY_DELAY_MS)
  }
}

function startServer(container: string, dataFolder: string) {
  const root = resolve('..')
  const databasePort = runDocker('port', container, '5432').split(':').at(-1)

  return spawn('dotnet', ['Server.dll'], {
    cwd: join(root, 'dist/server'),
    env: {
      ...process.env,
      ASPNETCORE_URLS: ADDRESS,
      Database: `Host=127.0.0.1;Port=${databasePort};Username=postgres;Password=test`,
      Data: dataFolder,
      Engine: join(root, 'dist/engine/bin/engine.mjs'),
      Generators__0__Name: 'VitePress',
      Generators__0__Folder: join(root, 'generators/vitepress'),
      Generators__1__Name: 'Tiny',
      Generators__1__Folder: join(root, 'server/Server.Tests/TinyGenerator'),
      NodeProgram: process.execPath,
      BlocksFolder: join(root, 'server/Server.Tests/ExampleBlocks'),
      Targets__0__Name: 'www',
      Targets__0__Kind: 'Folder',
      Targets__0__Folder: join(dataFolder, 'www'),
      Targets__0__Address: 'https://example.com/{site}/',
      Targets__0__Spaces__0: '*',
      GitHosts__0__Address: pathToFileURL(process.env.GIT_HOST_FOLDER!).href,
      GitHosts__0__Teams__0: '*',
    },
  })
}

async function waitForServer() {
  for (let i = 0; i < MAX_SERVER_TRIES; i++) {
    if (await isServerUp()) return
    await wait(RETRY_DELAY_MS)
  }
  throw new Error('It never answered.')
}

async function isServerUp() {
  try {
    const response = await fetch(`${ADDRESS}/health`)
    return response.ok
  } catch {
    return false
  }
}

async function registerAdmin() {
  await fetch(`${ADDRESS}/api/accounts`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(admin),
  })
}
