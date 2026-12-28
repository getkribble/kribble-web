// The engine as a long-running process of the server. Each line of the input is a request, and each line of the output
// is a response:
//
//   {"id": 1, "method": "info", "params": {"path": "a.md", "text": "# A"}}
//   {"id": 1, "result": {…}}  or  {"id": 1, "error": "what went wrong"}
//
// The client is server/Server/Shared/EngineProcess.cs.

import type { Readable, Writable } from 'node:stream'
import { getPageInfo, getProblems, merge, parsePage, relink } from '@kribble/engine'
import { getTemplateFields, readBuiltInTemplate } from '@kribble/engine/docx'
import { type PageSource, prepareImport } from '@kribble/engine/page-folder'
import { prepareSite } from '@kribble/engine/site'
import { findAddedBlocksFolder } from './blocks'
import { type ExportOptions, exportPage } from './export-page'
import { readLines } from './read-lines'

interface Request {
  id: number
  method: string
  params: unknown
}

const METHODS = {
  info({ path, text }: PageSource) {
    const page = parsePage(text)
    return { ...getPageInfo(page, path), problems: getProblems(page) }
  },

  /**
   * Rewrites links after a move. `moves` has the new paths by the old ones. Returns the pages whose text changed, at
   * their old paths.
   */
  relink({ moves, pages }: { moves: Record<string, string>; pages: PageSource[] }) {
    const newPaths = new Map(Object.entries(moves))
    const relinked = pages.map(({ path, text }) => {
      return { path, text: relink(text, { from: path, to: newPaths.get(path) ?? path, newPaths }) }
    })
    return relinked.filter((page, index) => page.text !== pages[index]!.text)
  },

  /** Returns null for a conflict. */
  merge({ base, mine, theirs }: { base: string; mine: string; theirs: string }) {
    return merge(base, mine, theirs) ?? null
  },

  /** Adapts imported pages to the rules of a space. `files` has the paths of the other files. */
  prepareImport({ pages, files }: { pages: PageSource[]; files: string[] }) {
    const texts = new Map(pages.map(({ path, text }) => [path, text]))
    return prepareImport({ root: '', pages: texts, files: new Set(files) })
  },

  /** Writes the content of a site for a generator. The pages are untrusted, so their theme isn't used. */
  async prepareSite({ source, target }: { source: string; target: string }) {
    await prepareSite(source, target, { hasCustomTheme: false, addedBlocksFolder: findAddedBlocksFolder() })
    return null
  },

  async exportPage(options: ExportOptions) {
    await exportPage(options)
    return null
  },

  /** `template` is base64. Throws for an unusable template. */
  getTemplateFields({ template }: { template: string }) {
    return getTemplateFields(Buffer.from(template, 'base64'))
  },

  async getBuiltInTemplate() {
    const template = await readBuiltInTemplate()
    return Buffer.from(template.write()).toString('base64')
  },
}

/** Runs until the input closes. Requests are concurrent, so that a site build doesn't block pages. */
export async function serve(input: Readable, output: Writable) {
  const answers = new Set<Promise<void>>()
  for await (const line of readLines(input)) {
    const answer = respond(line, output)
    answers.add(answer)
    void answer.finally(() => answers.delete(answer))
  }
  await Promise.all(answers)
}

async function respond(line: string, output: Writable) {
  let id: number | null = null
  let response: object
  try {
    const request = JSON.parse(line) as Request
    const { method, params } = request
    id = request.id
    if (!Object.hasOwn(METHODS, method)) throw new Error(`there is no method ${method}`)
    const run = METHODS[method as keyof typeof METHODS] as (params: unknown) => unknown
    response = { id, result: await run(params) }
  } catch (error) {
    response = { id, error: (error as Error).message }
  }
  output.write(JSON.stringify(response) + '\n')
}
