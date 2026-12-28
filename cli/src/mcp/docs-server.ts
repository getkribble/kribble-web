// An MCP server for the pages of a published site. Each line of the input is a request, and each line of the output
// is a response: https://modelcontextprotocol.io/specification

import type { Readable, Writable } from 'node:stream'
import { readLines } from '../read-lines'
import { VERSION } from '../product'
import { searchDocs } from './docs-search'
import { type DocsPage, type DocsSite, fetchDocsSite } from './docs-site'

interface Request {
  /** Not set for a notification. */
  id?: number | string
  method: string
  params?: { protocolVersion?: string; name?: string; arguments?: ToolArguments }
}

interface ToolArguments {
  query?: string
  page?: string
  language?: string
}

/** The features in use are the same in all of them. */
const PROTOCOL_VERSIONS = ['2025-11-25', '2025-06-18', '2025-03-26', '2024-11-05']
const PARSE_ERROR = -32700
const METHOD_NOT_FOUND = -32601
const MAX_SEARCH_RESULTS = 8
/** After this time the site is fetched again, for long-running agents. */
const SITE_LIFETIME = 5 * 60_000

const LANGUAGE = { type: 'string', description: 'Language code, such as hu. Defaults to the main language.' }

const TOOLS = [
  createTool('search_docs', 'Finds pages of the documentation by words. Read them with read_page.', {
    query: { type: 'string', description: 'Search terms, such as a feature, an option or an error message' },
    language: LANGUAGE,
  }),
  createTool('read_page', 'Returns a page of the documentation as markdown.', {
    page: { type: 'string', description: 'Path from search_docs or list_pages, address, or title of the page' },
  }),
  createTool('list_pages', 'Lists all pages of the documentation.', { language: LANGUAGE }),
]

function createTool(name: string, description: string, properties: Record<string, object>) {
  const required = Object.keys(properties).filter((property) => property !== 'language')
  return {
    name,
    description,
    inputSchema: { type: 'object', properties, required },
    annotations: { readOnlyHint: true },
  }
}

/** Runs until the input closes. */
export async function serveDocs(address: string, input: Readable, output: Writable) {
  const server = new DocsServer(address)
  for await (const line of readLines(input)) {
    if (line.trim() === '') continue
    const request = parseRequest(line)
    if (!request) {
      const error = { code: PARSE_ERROR, message: 'this line is no JSON' }
      output.write(JSON.stringify({ jsonrpc: '2.0', id: null, error }) + '\n')
      continue
    }
    const isNotification = request.id === undefined
    if (isNotification) continue
    const answer = await server.answer(request)
    output.write(JSON.stringify({ jsonrpc: '2.0', id: request.id, ...answer }) + '\n')
  }
}

function parseRequest(line: string) {
  try {
    return JSON.parse(line) as Request
  } catch {
    return undefined
  }
}

class DocsServer {
  private readonly address: string
  private site: DocsSite | undefined
  private fetchedAt = 0

  constructor(address: string) {
    this.address = address.endsWith('/') ? address : address + '/'
  }

  async answer({ method, params = {} }: Request) {
    switch (method) {
      case 'initialize':
        return { result: await this.initialize(params.protocolVersion) }
      case 'ping':
        return { result: {} }
      case 'tools/list':
        return { result: { tools: TOOLS } }
      case 'tools/call':
        return { result: await this.callTool(params.name, params.arguments ?? {}) }
    }
    return { error: { code: METHOD_NOT_FOUND, message: `there is no method ${method}` } }
  }

  private async initialize(wantedVersion = '') {
    return {
      protocolVersion: PROTOCOL_VERSIONS.includes(wantedVersion) ? wantedVersion : PROTOCOL_VERSIONS[0],
      capabilities: { tools: {} },
      serverInfo: { name: 'docs', version: VERSION },
      instructions: await this.getInstructions(),
    }
  }

  private async getInstructions() {
    try {
      const { title, description } = await this.getSite()
      return `Documentation of ${title} (${this.address}). ${description}`.trim()
    } catch (error) {
      return (error as Error).message // the tools report it too, and work once the site is back
    }
  }

  private async callTool(name = '', { query = '', page = '', language }: ToolArguments) {
    try {
      const site = await this.getSite()
      switch (name) {
        case 'search_docs':
          return createToolResult(describeSearch(getPages(site, language), query))
        case 'read_page':
          return createToolResult(this.readPage(site, page))
        case 'list_pages':
          return createToolResult(describeSite(site, getPages(site, language)))
      }
      throw new Error(`there is no tool ${name}`)
    } catch (error) {
      return { ...createToolResult((error as Error).message), isError: true }
    }
  }

  private async getSite() {
    const isOld = Date.now() - this.fetchedAt > SITE_LIFETIME
    if (!this.site || isOld) {
      this.site = await fetchDocsSite(this.address)
      this.fetchedAt = Date.now()
    }
    return this.site
  }

  private readPage({ pages }: DocsSite, name: string) {
    const wanted = name.replace(this.address, '').replace(/^\//, '').replace(/#.*$/, '')
    const page =
      pages.find(({ path, url }) => path === wanted || url === wanted) ??
      pages.find(({ title }) => title.toLowerCase() === name.toLowerCase())
    if (!page) throw new Error(`there is no page ${name}; search_docs and list_pages have the paths`)
    return `${page.text}\n\nSource: ${new URL(page.url, this.address).href}`
  }
}

function createToolResult(text: string) {
  return { content: [{ type: 'text', text }] }
}

function getPages({ pages }: DocsSite, language = '') {
  const pagesInLanguage = pages.filter((page) => page.language === language)
  if (pagesInLanguage.length === 0) throw new Error(`there are no pages in the language "${language}"`)
  return pagesInLanguage
}

function describeSearch(pages: DocsPage[], query: string) {
  const results = searchDocs(pages, query, MAX_SEARCH_RESULTS)
  if (results.length === 0) return `Nothing has "${query}". Try other words, or list_pages.`
  return results.map(({ page, excerpt }) => `${describePage(page)}\n  > ${excerpt}`).join('\n\n')
}

function describeSite({ title, description, otherLanguages }: DocsSite, pages: DocsPage[]) {
  const heading = [`# ${title}`, description]
  if (otherLanguages.length > 0) heading.push(`Other languages: ${otherLanguages.join(', ')}`)
  return `${heading.join('\n').trim()}\n\n${pages.map(describePage).join('\n')}`
}

function describePage({ title, description, section, path }: DocsPage) {
  const place = section.length > 0 ? ` [${section.join(' / ')}]` : ''
  return `- ${path} — ${title}${place}` + (description && `: ${description}`)
}
