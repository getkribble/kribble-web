import { execFileSync } from 'node:child_process'
import { cpSync, readdirSync, readFileSync, realpathSync, renameSync, rmSync, writeFileSync } from 'node:fs'
import { dirname, join } from 'node:path'

const root = import.meta.dirname
const dist = join(root, 'dist')
const product = readJson(join(root, 'product.json'))
/** Sibling repositories, used until their packages are published. */
const packages = ['../kribble-diagrams/typescript', '../kribble-engine/typescript', '../kribble-blocks/typescript']
const isWindows = process.platform === 'win32'

const steps = {
  engine: [buildEngine],
  all: [buildEngine, buildWeb, buildServer, installGenerators],
}
for (const step of steps[process.argv[2] ?? 'all']) step()

/** Writes the CLI to dist/engine, with the files that the engine needs at runtime. The folder is also the npm package. */
function buildEngine() {
  for (const folder of [...packages, 'cli']) {
    run('pnpm', ['install', '--frozen-lockfile'], { folder })
    run('pnpm', ['build'], { folder })
  }

  const target = join(dist, 'engine')
  rmSync(target, { recursive: true, force: true })
  cpSync(join(root, 'cli/dist'), target, { recursive: true })
  renameSync(join(target, 'bin/third-party-licenses.md'), join(target, 'third-party-licenses.md'))
  cpSync(join(root, 'cli/LICENSE'), join(target, 'LICENSE'))
  const engine = realpathSync(join(root, 'cli/node_modules/@kribble/engine'))
  cpSync(join(engine, 'assets'), join(target, 'assets'), { recursive: true })

  // pnpm keeps a package and its dependencies in one folder.
  const sharpFolder = dirname(realpathSync(join(engine, 'node_modules/sharp')))
  cpSync(sharpFolder, join(target, 'node_modules'), {
    recursive: true,
    dereference: true,
    filter: (path) => path !== join(sharpFolder, '@types'),
  })
  describeNpmPackage(target, readJson(join(engine, 'package.json')).dependencies.sharp)
}

/** npm leaves node_modules out of a package, and installs the sharp for the user's computer instead. */
function describeNpmPackage(folder, sharpVersion) {
  cpSync(join(root, 'cli/README.md'), join(folder, 'README.md'))
  const description = {
    ...readJson(join(root, 'cli/npm-package.json')),
    version: product.version,
    bin: { [product.command]: 'bin/engine.mjs' },
    dependencies: { sharp: sharpVersion },
  }
  writeFileSync(join(folder, 'package.json'), JSON.stringify(description, null, 2))
}

function buildWeb() {
  run('pnpm', ['install', '--frozen-lockfile'], { folder: 'web' })
  run('pnpm', ['build'], { folder: 'web' })
}

function buildServer() {
  rmSync(join(dist, 'server'), { recursive: true, force: true })
  run('dotnet', ['publish', 'Server', '-c', 'Release', '-o', join(dist, 'server')], { folder: 'server' })
  cpSync(join(root, 'web/dist'), join(dist, 'server/wwwroot'), { recursive: true })
  cpSync(join(root, 'LICENSE'), join(dist, 'server/LICENSE'))
}

/** The server runs generators from their own folder, so they only need their packages. */
function installGenerators() {
  for (const entry of readdirSync(join(root, 'generators'), { withFileTypes: true })) {
    if (entry.isDirectory()) run('pnpm', ['install', '--frozen-lockfile'], { folder: `generators/${entry.name}` })
  }
}

function run(command, args, { folder }) {
  execFileSync(command, args, {
    cwd: join(root, folder),
    stdio: 'inherit',
    shell: isWindows && command === 'pnpm', // it is a .cmd file, which needs a shell
  })
}

function readJson(file) {
  return JSON.parse(readFileSync(file, 'utf8'))
}
