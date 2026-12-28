import { readFile } from 'node:fs/promises'
import { join } from 'node:path'
import { loadCodeLanguages, parsePage, renderHtml } from '@kribble/engine'
import { findAddedBlocks } from '@kribble/engine/added-blocks'
import { findAddedBlocksFolder, loadAddedBlocks } from '../blocks'

export interface PreviewOptions {
  /** The path of the page in the open folder. */
  path: string
  /** The prefix of the addresses of pictures. */
  filePrefix: string
  /** The prefix of links to files that aren't pages. */
  linkPrefix: string
  isDark: boolean
}

let addedStyles = ''
let addedBehaviours: string[] = []

/** Has to finish before the first call of renderPreview, because VS Code doesn't wait for that. */
export async function loadBlocks() {
  await loadAddedBlocks()
  const folder = findAddedBlocksFolder()
  if (!folder) return

  const blocks = await findAddedBlocks(folder)
  const readAll = (paths: string[]) => Promise.all(paths.map((path) => readFile(join(folder, path), 'utf8')))
  addedStyles = (await readAll(blocks.flatMap(({ styles }) => styles ?? []))).join('\n')
  addedBehaviours = await readAll(blocks.flatMap(({ behaviour }) => behaviour ?? []))
}

export function loadColours(text: string) {
  return loadCodeLanguages(parsePage(text))
}

export function renderPreview(text: string, options: PreviewOptions) {
  const html = renderHtml(parsePage(text), {
    path: options.path,
    getFileAddress: (path) => options.filePrefix + path,
    hasLineMarks: true,
  })
  const content = markLines(html).replaceAll(`href="${options.filePrefix}`, `href="${options.linkPrefix}`)
  // An added style could otherwise end the element with </style>.
  const styles = addedStyles.replaceAll('</', '<\\/')
  const behaviours = Buffer.from(JSON.stringify(addedBehaviours)).toString('base64')
  return `<style>@layer page { ${styles} }</style>
<div class="page-preview${options.isDark ? ' dark' : ''}" data-behaviours="${behaviours}">
<div class="page">${content}</div>
</div>`
}

/** VS Code counts lines from 0, and finds them by this class. */
function markLines(html: string) {
  return html.replace(/<[a-z][^<>]* data-line="\d+"[^<>]*>/g, (tag) => {
    const withLine = tag.replace(/ data-line="(\d+)"/, (_, line: string) => ` data-line="${Number(line) - 1}"`)
    return / class="/.test(withLine)
      ? withLine.replace(' class="', ' class="code-line ')
      : withLine.replace(' data-line=', ' class="code-line" data-line=')
  })
}
