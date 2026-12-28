import { cpSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs'
import { createRequire } from 'node:module'
import { dirname, join } from 'node:path'

const require = createRequire(import.meta.url)
const target = join(import.meta.dirname, 'dist/live-page')
const previewTarget = join(import.meta.dirname, 'dist/vscode-preview')
const fontStyles = [
  '@fontsource-variable/inter/wght.css',
  '@fontsource-variable/inter/wght-italic.css',
  '@fontsource-variable/fraunces/full.css',
  '@fontsource-variable/fraunces/full-italic.css',
  '@fontsource-variable/jetbrains-mono/index.css',
].map((name) => require.resolve(name))
const pageStyles = [
  require.resolve('@kribble/engine/page-ui/page.css'),
  require.resolve('@kribble/blocks/page-ui/blocks.css'),
  join(import.meta.dirname, '../web/src/ui/colours.css'),
  join(import.meta.dirname, '../web/src/ui/elements.css'),
]

mkdirSync(join(target, 'files'), { recursive: true })
for (const file of fontStyles) copyFonts(file)
const livePageStyles = [...fontStyles, ...pageStyles, require.resolve('@kribble/engine/page-ui/live-page.css')]
writeFileSync(join(target, 'live-page.css'), readAll(livePageStyles))

const fontsInLivePage = readAll(fontStyles).replaceAll('url(./files/', 'url(../live-page/files/')
const previewStyles = readStyles(join(import.meta.dirname, 'src/vscode-preview/preview.css'))
mkdirSync(previewTarget, { recursive: true })
writeFileSync(
  join(previewTarget, 'preview.css'),
  `${fontsInLivePage}\n@layer page {\n${readAll(pageStyles)}\n}\n${previewStyles}`,
)

function readAll(files) {
  return files.map(readStyles).join('\n')
}

/** Inlines the imports of a file. */
function readStyles(file) {
  return readFileSync(file, 'utf8').replace(/@import '(.+)';/g, (_, path) => readStyles(join(dirname(file), path)))
}

/** Font styles have addresses such as url(./files/inter-latin-wght-normal.woff2). */
function copyFonts(styleFile) {
  for (const [, path] of readFileSync(styleFile, 'utf8').matchAll(/url\(\.\/(files\/[^)]+)\)/g)) {
    cpSync(join(dirname(styleFile), path), join(target, path))
  }
}
