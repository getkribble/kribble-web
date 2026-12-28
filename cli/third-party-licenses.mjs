import { readdirSync, readFileSync, realpathSync } from 'node:fs'
import { join, sep } from 'node:path'

const PACKAGES_FOLDER = `${sep}node_modules${sep}`
/** The fonts of the live page, which no script imports. */
const fontPackages = ['fraunces', 'inter', 'jetbrains-mono'].map((name) =>
  realpathSync(join(import.meta.dirname, 'node_modules/@fontsource-variable', name)),
)

export const thirdPartyLicensesPlugin = {
  name: 'third-party-licenses',
  generateBundle(_, bundle) {
    const files = Object.values(bundle).flatMap((chunk) => chunk.moduleIds ?? [])
    const folders = new Set([...files.map(getPackageFolder).filter(Boolean), ...fontPackages])
    const licenses = [...folders].map(readLicense).sort()
    this.emitFile({
      type: 'asset',
      fileName: 'third-party-licenses.md',
      source: `# Licences of the libraries and fonts in this program\n\n${licenses.join('\n')}`,
    })
  },
}

/** Undefined for a file that isn't from a package. */
function getPackageFolder(file) {
  const start = file.lastIndexOf(PACKAGES_FOLDER)
  if (start < 0) return undefined

  const [name, nameInScope] = file.slice(start + PACKAGES_FOLDER.length).split(sep)
  const packageName = name.startsWith('@') ? join(name, nameInScope) : name
  return join(file.slice(0, start), PACKAGES_FOLDER, packageName)
}

function readLicense(folder) {
  const { name, version, license } = JSON.parse(readFileSync(join(folder, 'package.json'), 'utf8'))
  const licenseFile = readdirSync(folder).find((file) => /^licen[sc]e/i.test(file))
  if (!licenseFile) throw new Error(`${name} has no file with its licence (${license}).`)
  return `## ${name} ${version} (${license})\n\n${readFileSync(join(folder, licenseFile), 'utf8').trim()}\n`
}
