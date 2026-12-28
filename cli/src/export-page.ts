import { readFile, realpath, writeFile } from 'node:fs/promises'
import { basename, dirname, isAbsolute, join, relative, sep } from 'node:path'
import { parsePage, toPrintDocument } from '@kribble/engine'
import { createWordDocument } from '@kribble/engine/docx'

export interface ExportOptions {
  pageFile: string
  documentFile: string
  /** The folder with all pages. Pictures are read from it, or from the page's folder for a page outside it. */
  root: string
  /** Defaults to the built-in template. */
  templateFile?: string
  fields: Record<string, string>
}

export async function exportPage({ pageFile, documentFile, root, templateFile, fields }: ExportOptions) {
  const isInRoot = isInside(root, pageFile)
  const pagesFolder = await realpath(isInRoot ? root : dirname(pageFile))
  const pagePath = isInRoot ? relative(root, pageFile).split(sep).join('/') : basename(pageFile)
  const page = parsePage(await readFile(pageFile, 'utf8'))
  const document = await createWordDocument(toPrintDocument(page, pagePath), {
    template: templateFile ? await readFile(templateFile) : undefined,
    fields,
    async readFile(path) {
      // Links can't lead out of the folder, also not through a symlink.
      const file = await realpath(join(pagesFolder, path))
      if (!isInside(pagesFolder, file)) throw new Error(`${path} isn't in the folder of the pages`)
      return readFile(file)
    },
  })
  await writeFile(documentFile, document)
}

function isInside(folder: string, file: string) {
  const path = relative(folder, file)
  return path !== '..' && !path.startsWith('..' + sep) && !isAbsolute(path)
}
