// A minimal generator: no theme, no search and no packages. A test uses it to check that
// only generators/vitepress depends on VitePress.
import { cpSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs'
import { dirname, join } from 'node:path'

const [contentFolder, targetFolder] = process.argv.slice(2)
const site = JSON.parse(readFileSync(join(contentFolder, 'content.json'), 'utf8'))
const [mainLanguage] = site.languages

cpSync(join(contentFolder, 'public'), targetFolder, { recursive: true })
for (const page of site.pages) {
  const file = join(targetFolder, page.file)
  mkdirSync(dirname(file), { recursive: true })
  writeFileSync(file, createPage(page))
}
console.log(`wrote ${site.pages.length} pages`)

function createPage(page) {
  if (page.redirectsTo) return `<meta http-equiv="refresh" content="0; url=${toAddress(page.redirectsTo)}">`

  const links = mainLanguage.top.map((item) => `<a href="${escapeHTML(toAddress(item.link))}">${escapeHTML(item.text)}</a>`)
  const html = readFileSync(join(contentFolder, 'pages', page.file), 'utf8')
  return `<!doctype html><title>${escapeHTML(page.title)}</title><nav>${links.join(' ')}</nav><main>${html}</main>`
}

/** Adds the base path to addresses that start with a slash. */
function toAddress(link) {
  return link.startsWith('/') ? site.base + link.slice(1) : link
}

function escapeHTML(text) {
  return text.replaceAll('&', '&amp;').replaceAll('<', '&lt;').replaceAll('"', '&quot;')
}
