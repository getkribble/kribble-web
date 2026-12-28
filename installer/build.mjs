import { execFileSync } from 'node:child_process'
import { cpSync, existsSync, mkdirSync, readdirSync, readFileSync, realpathSync, rmSync, statSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'

const PLATFORM = ['--os=linux', '--cpu=x64', '--libc=glibc']
/** Where install.sh puts the program. */
const PROGRAM_FOLDER = '/opt/kribble'
const DATA_FOLDER = '/var/lib/kribble'

const installer = import.meta.dirname
const root = join(installer, '..')
const dist = join(root, 'dist')
const enginePackage = realpathSync(join(root, 'cli/node_modules/@kribble/engine'))
const blocksPackage = realpathSync(join(root, 'cli/node_modules/@kribble/blocks'))

const { version } = readJson(join(root, 'product.json'))
const releaseName = `kribble-${version}-linux-x64`
const release = join(dist, 'release', releaseName)

rmSync(join(dist, 'release'), { recursive: true, force: true })
mkdirSync(release, { recursive: true })
for (const file of ['install.sh', 'kribble.service', 'appsettings.json']) cpSync(join(installer, file), join(release, file))
for (const page of ['installation.md', 'updates-and-backups.md']) cpSync(join(root, 'docs', page), join(release, page))
cpSync(join(root, 'LICENSE'), join(release, 'LICENSE'))
addServer()
addEngine()
addGenerator('vitepress')
packArchive()
console.log(join(dist, 'release', `${releaseName}.tar.gz`))

/**
 * Packs the files as owned by root. Windows has no executable flag, so a list sets the mode of each file. That takes
 * bsdtar, which is tar on Windows, and in the package libarchive-tools on Ubuntu.
 */
function packArchive() {
  const isWindows = process.platform === 'win32'
  const tar = isWindows ? join(process.env.SystemRoot, 'System32/tar.exe') : 'bsdtar'
  const folder = join(dist, 'release')
  const listFile = join(folder, 'files.mtree')

  const paths = readdirSync(release, { recursive: true }).map((path) => `${releaseName}/${path.replaceAll('\\', '/')}`)
  const neededPaths = [releaseName, ...paths.sort()].filter((path) => !path.includes('/node_modules/.bin'))
  writeFileSync(listFile, ['#mtree', '/set uid=0 gid=0 uname=root gname=root', ...neededPaths.map(describeFile), ''].join('\n'))
  execFileSync(tar, ['-czf', `${releaseName}.tar.gz`, '@files.mtree'], { cwd: folder, stdio: 'inherit' })
  rmSync(listFile)
}

function describeFile(path) {
  const file = join(dist, 'release', path)
  if (statSync(file).isDirectory()) return `${path} type=dir mode=0755`

  const start = readFileSync(file).subarray(0, 4).toString('latin1')
  const isProgram = start.startsWith('#!') || start === '\x7fELF'
  return `${path} type=file mode=${isProgram ? '0755' : '0644'} contents=${path}`
}

/** Its settings have the paths of the other parts. The administrator's settings override them. */
function addServer() {
  const target = join(release, 'server')
  const unneeded = ['Server.exe', 'Server', 'Server.pdb', 'appsettings.Development.json']
  const source = join(dist, 'server')
  cpSync(source, target, { recursive: true, filter: (path) => !unneeded.some((file) => path === join(source, file)) })

  const settingsFile = join(target, 'appsettings.json')
  const settings = {
    ...readJson(settingsFile),
    Data: DATA_FOLDER,
    Engine: `${PROGRAM_FOLDER}/engine/bin/engine.mjs`,
    Generators: [{ Name: 'VitePress', Folder: `${PROGRAM_FOLDER}/generators/vitepress` }],
  }
  writeFileSync(settingsFile, JSON.stringify(settings, null, 2))
}

/** The engine has its packages in its own files, except for sharp. */
function addEngine() {
  const target = join(release, 'engine')
  for (const name of ['bin', 'assets', 'live-page', 'LICENSE', 'third-party-licenses.md']) {
    cpSync(join(dist, 'engine', name), join(target, name), { recursive: true })
  }

  const packages = installForLinux(enginePackage, join(dist, 'release/engine-packages'))
  const { dependencies } = readJson(join(packages, 'sharp/package.json'))
  const withSharp = ['sharp', '@img', ...Object.keys(dependencies)].filter((name) => !name.startsWith('@img/'))
  for (const name of withSharp) cpSync(join(packages, name), join(target, 'node_modules', name), { recursive: true })
  rmSync(join(dist, 'release/engine-packages'), { recursive: true })
}

function addGenerator(name) {
  const source = join(root, 'generators', name)
  const target = join(release, 'generators', name)
  const unneeded = ['node_modules', 'work'].map((folder) => join(source, folder))
  cpSync(source, target, { recursive: true, filter: (path) => !unneeded.includes(path) })

  const packages = installForLinux(source, target)
  rmSync(join(packages, '@kribble'), { recursive: true, force: true }) // links to local folders
  for (const [packageName, folder] of [['engine', enginePackage], ['blocks', blocksPackage]]) {
    for (const part of ['package.json', 'dist', 'src']) {
      cpSync(join(folder, part), join(packages, '@kribble', packageName, part), { recursive: true })
    }
  }
}

/** Installs the packages of a folder as real files instead of links, and returns their path. */
function installForLinux(source, target) {
  mkdirSync(target, { recursive: true })
  for (const file of readdirSync(source).filter((name) => /^(package\.json|pnpm-.*\.yaml)$/.test(name))) {
    cpSync(join(source, file), join(target, file))
  }
  // Copies, because the tar of Windows mixes up the hard links that pnpm otherwise creates.
  const asFiles = ['--config.node-linker=hoisted', '--config.package-import-method=copy']
  const args = ['install', '--prod', '--frozen-lockfile', ...asFiles, ...PLATFORM]
  execFileSync('pnpm', args, { cwd: target, stdio: 'inherit', shell: process.platform === 'win32' })

  const packages = join(target, 'node_modules')
  removeAlpinePackages(packages)
  return packages
}

/** pnpm also installs the packages for Alpine, whose names contain musl. */
function removeAlpinePackages(packages) {
  for (const scope of ['@img', '@rollup'].map((name) => join(packages, name)).filter((folder) => existsSync(folder))) {
    for (const name of readdirSync(scope).filter((name) => name.includes('musl'))) rmSync(join(scope, name), { recursive: true })
  }
}

function readJson(file) {
  return JSON.parse(readFileSync(file, 'utf8'))
}
