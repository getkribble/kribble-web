import { execFileSync } from 'node:child_process'
import { createHash } from 'node:crypto'
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'

const REPOSITORY = 'getkribble/kribble-web'
const IMAGE = 'ghcr.io/getkribble/kribble'
const NPM_REGISTRY = ['--registry', 'https://registry.npmjs.org']

const options = process.argv.slice(2)
const unknownOption = options.find((option) => !['--docker', '--npm'].includes(option))
if (unknownOption) throw new Error(`Unknown option: ${unknownOption}. Use: node release.mjs [--docker] [--npm]`)
const isWithDocker = options.includes('--docker')
const isWithNpm = options.includes('--npm')

const folder = mkdtempSync(join(tmpdir(), 'kribble-release-'))
try {
  release()
} finally {
  rmSync(folder, { recursive: true, force: true, maxRetries: 5 })
}

function release() {
  checkLogins()

  run('git', ['clone', '--depth', '1', `https://github.com/${REPOSITORY}.git`, '.'])
  const { version } = JSON.parse(readFileSync(join(folder, 'product.json'), 'utf8'))
  checkIsNew(version)

  run('node', ['build.mjs'])
  run('node', ['installer/build.mjs'])
  if (isWithDocker) buildImage(version)

  createDraft(version)
  if (isWithDocker) pushImage(version)
  if (isWithNpm) run('npm', ['publish', './dist/engine', '--access', 'public', ...NPM_REGISTRY])
}

/** Before the build, which takes minutes. */
function checkLogins() {
  const user = read('gh', ['api', 'user', '--jq', '.login'])
  if (isWithDocker) {
    const token = read('gh', ['auth', 'token'])
    execFileSync('docker', ['login', 'ghcr.io', '--username', user, '--password-stdin'], { input: token })
  }
  if (isWithNpm) run('npm', ['whoami', ...NPM_REGISTRY])
}

function checkIsNew(version) {
  const list = ['release', 'list', '--repo', REPOSITORY, '--limit', '100', '--json', 'tagName', '--jq', '.[].tagName']
  const tags = read('gh', list).split('\n')
  if (tags.includes(`v${version}`)) {
    throw new Error(`v${version} already has a release or a draft. Change the version in product.json, or delete the draft.`)
  }
}

function buildImage(version) {
  const tags = ['--tag', `${IMAGE}:${version}`, '--tag', `${IMAGE}:latest`]
  const source = `org.opencontainers.image.source=https://github.com/${REPOSITORY}`
  run('docker', ['build', ...tags, '--label', source, '.'])
}

function pushImage(version) {
  run('docker', ['push', `${IMAGE}:${version}`])
  run('docker', ['push', `${IMAGE}:latest`])
}

function createDraft(version) {
  const archive = `kribble-${version}-linux-x64.tar.gz`
  const files = join(folder, 'dist/release')
  const checksum = createHash('sha256').update(readFileSync(join(files, archive))).digest('hex')
  writeFileSync(join(files, 'SHA256SUMS'), `${checksum}  ${archive}\n`)

  const commit = read('git', ['rev-parse', 'HEAD'])
  const description = ['--draft', '--target', commit, '--title', version, '--generate-notes']
  const uploads = [join(files, archive), join(files, 'SHA256SUMS')]
  run('gh', ['release', 'create', `v${version}`, '--repo', REPOSITORY, ...description, ...uploads])
}

function run(command, args) {
  // npm is a .cmd file on Windows, which needs a shell.
  const shell = process.platform === 'win32' && command === 'npm'
  execFileSync(command, args, { cwd: folder, stdio: 'inherit', shell })
}

function read(command, args) {
  return execFileSync(command, args, { cwd: folder, encoding: 'utf8' }).trim()
}
