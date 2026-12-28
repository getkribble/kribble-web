import { createHash } from 'node:crypto'
import { createServer, type IncomingHttpHeaders, type IncomingMessage } from 'node:http'
import type { AddressInfo } from 'node:net'
import { text as readText } from 'node:stream/consumers'
import type { ServerPage } from '../src/localsync/api'

export const TOKEN = 'the right token'

/** Has one space, called team, and one user, Anna. */
export class PretendServer {
  readonly pages = new Map<string, ServerPage>()
  readonly files = new Map([['_assets/map.png', 'a map']])
  readonly blockFiles = new Map<string, string>()
  private readonly http = createServer(async (request, response) => {
    const { status = 200, contentType = 'application/json', body } = await this.answer(request)
    response.writeHead(status, { 'Content-Type': contentType }).end(body)
  })

  save(path: string, text: string) {
    const version = (this.pages.get(path)?.version ?? 0) + 1
    this.pages.set(path, { path, version, text })
  }

  /** Paths of pages and files, in the order of the requests. */
  readonly downloads: string[] = []

  /** The headers of the MCP messages. */
  readonly mcpHeaders: IncomingHttpHeaders[] = []

  /** Returns the address. */
  async start() {
    await new Promise<void>((resolve) => this.http.listen(0, '127.0.0.1', resolve))
    return `http://127.0.0.1:${(this.http.address() as AddressInfo).port}`
  }

  stop() {
    this.http.close()
    this.http.closeAllConnections()
  }

  private async answer(request: IncomingMessage): Promise<{ status?: number; contentType?: string; body?: string }> {
    const isAnna = request.headers.authorization === `Bearer ${TOKEN}`
    if (request.url === '/api/me') {
      return { body: JSON.stringify({ user: isAnna ? { name: 'Anna' } : null, blocks: [...this.blockFiles.keys()] }) }
    }
    if (request.url === '/api/blocks') return { body: JSON.stringify([...this.blockFiles.keys()]) }
    if (request.url!.startsWith('/api/blocks/')) {
      return { body: this.blockFiles.get(decodeURIComponent(request.url!.slice('/api/blocks/'.length))) }
    }
    if (!isAnna) return { status: 401 }
    if (request.url === '/mcp') return this.answerMcp(request)

    const [, kind, path = ''] = /^\/api\/spaces\/team\/(notes|files)\/?(.*)$/.exec(decodeURIComponent(request.url!))!
    const isSaving = request.method === 'PUT'
    if (path && !isSaving) this.downloads.push(path)
    const content = await readText(request)
    if (kind === 'files') {
      if (isSaving) this.files.set(path, content)
      if (path) return { body: this.files.get(path)! }
      return { body: JSON.stringify([...this.files].map(([path, text]) => ({ path, hash: hash(text) }))) }
    }
    if (isSaving) {
      const { text, baseVersion } = JSON.parse(content) as { text: string; baseVersion: number }
      if (baseVersion !== (this.pages.get(path)?.version ?? 0)) return { status: 409 }
      this.save(path, text)
    }
    return { body: JSON.stringify(path ? this.pages.get(path) : [...this.pages.values()].map(({ path, version }) => ({ path, version, title: `Title of ${path}` }))) }
  }

  /** Like the real server: initialize as JSON, and tools as an event stream. */
  private async answerMcp(request: IncomingMessage) {
    this.mcpHeaders.push(request.headers)
    const { id, method, params } = JSON.parse(await readText(request)) as { id?: number; method: string; params?: { name: string } }
    if (id === undefined) return { status: 202 }
    if (method === 'initialize') return { body: JSON.stringify({ id, result: { protocolVersion: '2025-11-25' } }) }
    if (method === 'tools/call') {
      const message = JSON.stringify({ id, result: { content: [{ type: 'text', text: `from ${params!.name}` }] } })
      return { contentType: 'text/event-stream', body: `event: message\ndata: ${message}\n\n` }
    }
    if (method === 'broken') return { status: 502, contentType: 'text/html', body: '<h1>Bad gateway</h1>' }
    return { status: 400, body: JSON.stringify({ id: null, error: { code: -32601, message: 'no such method' } }) }
  }
}

function hash(text: string) {
  return createHash('sha256').update(text).digest('hex')
}
