import { escapePath, merge } from '@kribble/engine'
import { fetchWithLogin } from '../fetch-from-server'
import type { Login } from '../profiles'
import type { SyncedPage } from './state'

export interface ListedPage {
  path: string
  title: string
  version: number
}

export interface ServerPage extends Omit<ListedPage, 'title'> {
  text: string
}

export interface ServerFile {
  path: string
  hash: string
}

/** The server has a newer version than the one that the change was made from. */
export class ConflictError extends Error {}

export class SpaceApi {
  private readonly login: Login
  private readonly basePath: string

  constructor(login: Login, space: string) {
    this.login = login
    this.basePath = `/api/spaces/${encodeURIComponent(space)}/`
  }

  async listPages() {
    return this.getJson<ListedPage[]>('notes')
  }

  async getPage(path: string) {
    return this.getJson<ServerPage>('notes/' + escapePath(path))
  }

  async listFiles() {
    return this.getJson<ServerFile[]>('files')
  }

  async getFile(path: string) {
    const response = await this.send('files/' + escapePath(path))
    return new Uint8Array(await response.arrayBuffer())
  }

  async uploadFile(path: string, content: Uint8Array<ArrayBuffer>) {
    await this.send('files/' + escapePath(path), {
      method: 'PUT',
      headers: { 'Content-Type': 'application/octet-stream' },
      body: content,
    })
  }

  /** Saves a text that was made from `base`. Throws a ConflictError when the server has a newer version. */
  private async savePage(path: string, text: string, base: SyncedPage): Promise<SyncedPage> {
    const response = await this.send('notes/' + escapePath(path), {
      method: 'PUT',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ text, baseVersion: base.version }), // version 0 is for a new page
    })
    const { version } = (await response.json()) as ListedPage
    return { version, text }
  }

  /**
   * Saves a text that was made from `base`. Merges with a newer version on the server, and tries once more.
   * A ConflictError then means that both sides changed the same lines, or that the page was saved yet again.
   */
  async saveOrMergePage(path: string, text: string, base: SyncedPage): Promise<SyncedPage> {
    try {
      return await this.savePage(path, text, base)
    } catch (error) {
      if (!(error instanceof ConflictError)) throw error
      const theirs = await this.getPage(path)
      const merged = merge(base.text, text, theirs.text)
      if (merged === undefined) throw error
      return this.savePage(path, merged, theirs)
    }
  }

  private async getJson<T>(path: string) {
    const response = await this.send(path)
    return (await response.json()) as T
  }

  /** `path` is relative to the address of the space. */
  private async send(path: string, request: RequestInit = {}) {
    const response = await fetchWithLogin(this.login, this.basePath + path, request)
    if (response.ok) return response
    if (response.status === 409) throw new ConflictError('conflict')
    throw new Error(`${path}: ${response.status} ${response.statusText} ${await readDetail(response)}`.trim())
  }
}

/** The server's error message, if there is one. */
async function readDetail(response: Response) {
  try {
    return ((await response.json()) as { detail?: string }).detail ?? ''
  } catch {
    return ''
  }
}
