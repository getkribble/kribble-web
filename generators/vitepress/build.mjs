//   node build.mjs <content folder> <out folder>
//   node build.mjs <content folder> --dev      serves it, with live reload of the theme
import { createHash } from 'node:crypto'
import { cpSync, existsSync, mkdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { dirname, join, resolve } from 'node:path'
import { build, createServer } from 'vitepress'

const [contentFolder, target] = process.argv.slice(2).map((argument) => (argument === '--dev' ? argument : resolve(argument)))
if (!target) throw new Error('usage: node build.mjs <content folder> <out folder>')

// Inside this folder, because Node looks for packages in the folders above a file. The name is
// stable, so that the next build removes what an interrupted one left.
const workName = createHash('sha256').update(contentFolder).digest('hex').slice(0, 16)
const workFolder = join(import.meta.dirname, 'work', workName)

// Read by config.ts.
process.env.SITE_CONTENT = contentFolder
process.env.SITE_WORK = workFolder

/** Breaks up words of a page that VitePress would take for its own. */
const ZERO_WIDTH_SPACE = '\u200b'

rmSync(workFolder, { recursive: true, force: true })
writeSources()
writeConfig()
if (target === '--dev') {
  const server = await createServer(workFolder)
  await server.listen()
  server.printUrls()
} else {
  try {
    await build(workFolder, { outDir: target })
  } finally {
    rmSync(workFolder, { recursive: true, force: true, maxRetries: 10 })
  }
}

function writeSources() {
  const content = JSON.parse(readFileSync(join(contentFolder, 'content.json'), 'utf8'))
  for (const page of content.pages) {
    const sourceFile = join(workFolder, 'pages', page.file.replace(/\.html$/, '.md'))
    mkdirSync(dirname(sourceFile), { recursive: true })
    writeFileSync(sourceFile, createSource(page, content.base))
  }

  const customTheme = join(contentFolder, 'custom')
  if (existsSync(customTheme)) cpSync(customTheme, join(workFolder, 'custom'), { recursive: true })
}

function createSource(page, base) {
  const settings = { ...page, search: !page.isLanding && !page.redirectsTo }
  if (page.isLanding) Object.assign(settings, { layout: 'page', sidebar: false })

  // VitePress writes these values into a script element.
  const values = JSON.stringify(settings).replace(/<(?=\/script)/gi, `<${ZERO_WIDTH_SPACE}`)
  // JSON is valid YAML. VitePress also replaces <!--@include: file--> here, before it reads the YAML.
  const json = values.replaceAll('<', '\\u003c')
  // VitePress marks the parts that it cuts out of the page's script with __VP_STATIC_START__ and __VP_STATIC_END__.
  return `---\n${json}\n---\n${createBody(page, base)}\n`.replaceAll('__VP_', `__VP${ZERO_WIDTH_SPACE}_`)
}

function createBody(page, base) {
  if (page.redirectsTo) return `<meta http-equiv="refresh" content="0; url=${base}${page.redirectsTo.slice(1)}">`

  // On one line, because markdown continues after an empty line in HTML. v-pre keeps Vue from
  // evaluating {{ }} in a page.
  const html = readFileSync(join(contentFolder, 'pages', page.file), 'utf8')
  const className = page.isLanding ? 'page landing' : 'page'
  return `<div class="${className}" v-pre>${html.replace(/[\r\n]/g, '&#10;')}</div>`
}

/**
 * Gives each build its own config and theme, which only point to the shared ones. VitePress keeps
 * temporary files next to its config, and builds with the same one would delete each other's.
 */
function writeConfig() {
  const configFolder = join(workFolder, '.vitepress')
  mkdirSync(join(configFolder, 'theme'), { recursive: true })
  writeFileSync(join(configFolder, 'config.ts'), "export { default } from '../../../.vitepress/config'\n")
  writeFileSync(join(configFolder, 'theme/index.ts'), "export { default } from '../../../../.vitepress/theme'\n")
}
