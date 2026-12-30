import { saveFile } from './browser'
import { ApiError } from './errors'
import { escapePath } from './paths'

export type Role = 'none' | 'reader' | 'writer' | 'owner'

export interface Me {
  product: string
  /** The operator of the server. The name is empty until it is set. */
  organisation: { name: string; picture: string | null }
  user: { userId: string; name: string; email: string; isAdmin: boolean } | null
  /** True when users can sign in with LDAP or Active Directory, so with a username instead of an email address. */
  hasDirectory: boolean
  /** True while the server has no accounts. */
  isNew: boolean
  blocks: AddedBlock[]
}

export interface AddedBlock {
  definition: string
  styles: string | null
  behaviour: string | null
}

export interface Team {
  slug: string
  name: string
  /** The hash of the picture. */
  picture: string | null
  /** For the private spaces of the user. */
  isPersonal: boolean
  /** False for a user who only has a role in some of its spaces. */
  isMember: boolean
  isOwner: boolean
}

export interface Administrator {
  userId: string
  name: string
  email: string
}

export interface TeamMember {
  userId: string
  name: string
  email: string
  isOwner: boolean
}

export interface TeamSize {
  slug: string
  name: string
  members: number
  spaces: number
}

export interface Space {
  id: string
  slug: string
  name: string
  /** The slug of its team. */
  team: string
  /** Only for one person, without members, sites or git. */
  isPersonal: boolean
  /** The role of every team member. */
  teamRole: Role
  /** The role of the user. */
  role: Role
  /** For a git branch: the slug of the space with the main branch. */
  parent: string | null
}

export interface Member {
  userId: string
  name: string
  email: string
  role: Role
}

export interface NoteSummary {
  path: string
  title: string
  description: string
  order: number | null
  version: number
  updatedAt: string
  hasOnlyTitle: boolean
}

export interface Note {
  path: string
  text: string
  version: number
  title: string
  updatedAt: string
}

export interface Version {
  version: number
  path: string
  authorId: string | null
  author: string | null
  tokenName: string | null
  note: string
  createdAt: string
}

export interface Comment {
  id: string
  replyTo: string | null
  authorId: string | null
  author: string | null
  tokenName: string | null
  text: string
  createdAt: string
  editedAt: string | null
  resolvedAt: string | null
}

/** A link that shows a page, folder or space to anyone without an account. */
export interface ShareLink {
  id: string
  /** The path of a page or folder. Empty for the whole space. */
  path: string
  /** The end of its address. */
  secret: string
  author: string
  createdAt: string
  /** Null for a link that never expires. */
  expiresAt: string | null
  /** False when the author can no longer edit the space. */
  isWorking: boolean
}

/** What a link shows. Folders around the shared path have the name * in all paths. */
export interface SharedContent {
  /** The path of a page or folder. Empty for a whole space. */
  path: string
  name: string
  notes: NoteSummary[]
}

export type SharedNote = Pick<Note, 'path' | 'text' | 'title' | 'updatedAt'>

export interface SearchResult {
  space: string
  spaceName: string
  /** The git branch, or null for the main one. */
  branch: string | null
  path: string
  title: string
  /** Matches are between \u0001 and \u0002. */
  snippet: string
}

export interface DeletedNote {
  id: string
  path: string
  title: string
  deletedAt: string
}

export interface AccessToken {
  id: string
  name: string
  canWrite: boolean
  expiresAt: string | null
  lastUsedAt: string | null
}

/** An entry in a site's top menu: a link, or a folder whose pages get their own menu. */
export interface NavItem {
  text?: string | null
  link?: string | null
  folder?: string | null
}

/** The first page of a site, when it isn't a page of the space. */
export interface LandingPage {
  title?: string | null
  /** In the page language. */
  text?: string | null
  picture?: string | null
  buttons?: NavItem[] | null
  cards?: LandingCard[] | null
}

export interface LandingCard extends NavItem {
  description?: string | null
  picture?: string | null
}

export interface SiteSettings {
  title: string
  description?: string
  /** The path of a file in the space. Defaults to the organisation's picture. */
  logo?: string
  /** Colours are as #d97706. Undefined for the default. */
  colour?: string
  background?: string
  darkBackground?: string
  /** 'sans' for the font of the text. */
  headingFont?: string
  landing?: LandingPage | null
  nav?: NavItem[]
  /** Addresses that show as icons at the top. */
  socialLinks?: string[]
  footer?: string
  /** Language names by folder. The main language has the empty folder. */
  languages?: Record<string, string>
}

export interface Site {
  id: string
  folder: string
  slug: string
  /** The publish target. Empty for this server. */
  target: string
  /** Empty for the first generator of the server. */
  generator: string
  address: string
  settings: SiteSettings
  isPublic: boolean
  status: 'new' | 'waiting' | 'building' | 'ready' | 'failed'
  log: string
  /** The number of the last successful build. 0 before the first one. */
  build: number
  builtAt: string | null
  /** When the last successful build read the pages. */
  pagesReadAt: string | null
  /** The number of pages that changed since then. */
  unpublishedChanges: number
}

export interface NewSite {
  folder: string
  slug: string
  target: string
  generator: string
  settings: SiteSettings
  isPublic: boolean
}

export type SiteChanges = Pick<NewSite, 'generator' | 'settings' | 'isPublic'>

export interface SiteList {
  isAvailable: boolean
  targets: string[]
  generators: string[]
  sites: Site[]
}

export interface GitConnection {
  id: string
  /** Empty when the whole space is connected. */
  folder: string
  address: string
  /** Empty for the whole repository. */
  repositoryFolder: string
  /** True when pages can only be changed on other branches. */
  isMainReadOnly: boolean
  /** The commit message, with placeholders such as {{Change}}. Empty for the default. */
  commitMessage: string
  /** The last time that the git host reported a commit. */
  webhookReceivedAt: string | null
  /** The open branches, always including the main one. */
  branches: GitBranch[]
}

export interface GitBranch {
  id: string
  name: string
  isMain: boolean
  /** True for a main branch that Kribble can't change. */
  isReadOnly: boolean
  /** The slug of the space with its pages. */
  space: string
  /** Pages that aren't in git yet. Empty for a branch in another space than the open one. */
  uncommittedPaths: string[]
  /** Uncommitted pages that git changed at the same lines. */
  conflictingPaths: string[]
  skippedFiles: { path: string; reason: string }[]
  /** Why the last fetch or commit failed. Empty when it worked. */
  error: string
  checkedAt: string | null
  /** True while a fetch or a commit is pending or running. */
  isSyncing: boolean
}

/** A Word template. `fields` are the values that it needs besides those of the page. */
export interface Template {
  id: string
  name: string
  fields: string[]
}

export interface Overview {
  spaces: { space: string; pages: number }[]
  changes: RecentChange[]
}

export interface RecentChange {
  space: string
  path: string
  title: string
  version: number
  authorId: string | null
  author: string | null
  tokenName: string | null
  createdAt: string
}

/** `path` is the page or folder to open. */
export interface ImportResult {
  path: string
  pages: number
  files: number
  leftOut: number
  problems: number
}

export interface NoteChanged {
  path: string
  /** 0 when the page is no longer at this path. */
  version: number
  /** The id of the user. */
  by: string
}

export type PictureOwner = 'me' | 'organisation' | `teams/${string}`

async function request(method: string, address: string, body?: unknown) {
  const options: RequestInit = { method }
  if (body instanceof Blob) {
    options.body = body
  } else if (body !== undefined) {
    options.body = JSON.stringify(body)
    options.headers = { 'Content-Type': 'application/json' }
  }

  const response = await fetch(`/api${address}`, options)
  if (!response.ok) throw new ApiError(response.status, await readErrorMessage(response))
  return response
}

async function readErrorMessage(response: Response) {
  const defaultMessage = `The server answered ${response.status}.`
  const text = await response.text()
  try {
    const problem = JSON.parse(text) as { detail?: string }
    return problem.detail ?? defaultMessage
  } catch {
    return defaultMessage // no JSON, such as an error page of a proxy
  }
}

async function requestJson<T>(method: string, address: string, body?: unknown): Promise<T> {
  const response = await request(method, address, body)
  const text = await response.text()
  return (text ? JSON.parse(text) : undefined) as T
}

async function requestWithoutResult(method: string, address: string, body?: unknown) {
  await request(method, address, body)
}

async function download(method: string, address: string, body?: unknown) {
  const response = await request(method, address, body)
  const disposition = response.headers.get('Content-Disposition') ?? ''
  const encodedName = /filename\*=UTF-8''([^;]+)/.exec(disposition)?.[1] ?? 'document'
  saveFile(await response.blob(), decodeURIComponent(encodedName))
}

/** True for the hidden spaces with the pages of git branches. */
export function isBranchSpace(slug: string) {
  return slug.startsWith('~')
}

export const api = {
  getMe() {
    return requestJson<Me>('GET', '/me')
  },
  register(account: { name: string; email: string; password: string; invite?: string }) {
    return requestWithoutResult('POST', '/accounts', account)
  },
  signIn(credentials: { email: string; password: string }) {
    return requestWithoutResult('POST', '/session', credentials)
  },
  signOut() {
    return requestWithoutResult('DELETE', '/session')
  },
  changePassword(passwords: { current: string; next: string }) {
    return requestWithoutResult('PUT', '/me/password', passwords)
  },

  /** Picture hashes by user id. */
  getPictures() {
    return requestJson<Record<string, string>>('GET', '/pictures')
  },
  setPicture(owner: PictureOwner, picture: Blob) {
    return requestWithoutResult('PUT', `/${owner}/picture`, picture)
  },
  deletePicture(owner: PictureOwner) {
    return requestWithoutResult('DELETE', `/${owner}/picture`)
  },
  getAdministrators() {
    return requestJson<Administrator[]>('GET', '/administrators')
  },
  addAdministrator(email: string) {
    return requestWithoutResult('POST', '/administrators', { email })
  },
  deleteAdministrator(userId: string) {
    return requestWithoutResult('DELETE', `/administrators/${userId}`)
  },
  renameOrganisation(name: string) {
    return requestWithoutResult('PUT', '/organisation', { name })
  },

  getTokens() {
    return requestJson<AccessToken[]>('GET', '/tokens')
  },
  /** Without `days` the token doesn't expire. */
  addToken(token: { name: string; canWrite: boolean; days?: number }) {
    return requestJson<{ token: string }>('POST', '/tokens', token)
  },
  deleteToken(id: string) {
    return requestWithoutResult('DELETE', `/tokens/${id}`)
  },

  downloadBuiltInTemplate() {
    return download('GET', '/templates/built-in')
  },

  /** The teams that the user is in, or can see a space of. */
  getTeams() {
    return requestJson<Team[]>('GET', '/teams')
  },
  getAllTeams() {
    return requestJson<TeamSize[]>('GET', '/teams/all')
  },
  addTeam(name: string, slug: string) {
    return requestJson<Team>('POST', '/teams', { name, slug })
  },

  /** The user's personal team. The server adds it with a first space when the user doesn't have one yet. */
  getOrAddPersonalTeam() {
    return requestJson<Team>('POST', '/teams/personal')
  },

  getOverview(team: string) {
    return requestJson<Overview>('GET', `/home?team=${team}`)
  },
  getSpaces() {
    return requestJson<Space[]>('GET', '/spaces')
  },
  addSpace(space: { name: string; slug: string; team: string; teamRole: Role }) {
    return requestJson<Space>('POST', '/spaces', space)
  },
  /** With `branchSpace`, its pages are searched instead of the main ones. */
  /** Searches a place, or without one the whole team. */
  search(words: string, team: string, place: { space: string; folder: string } | null, branchSpace: string | null) {
    const where = place ? `space=${place.space}&folder=${encodeURIComponent(place.folder)}` : `team=${team}`
    const branch = branchSpace ? `&branch=${branchSpace}` : ''
    return requestJson<SearchResult[]>('GET', `/search?words=${encodeURIComponent(words)}&${where}${branch}`)
  },
}

/** For visitors with a share link, also without an account. */
export function createSharedApi(secret: string) {
  const root = `/shared/${encodeURIComponent(secret)}`

  return {
    getContent() {
      return requestJson<SharedContent>('GET', root)
    },
    getNote(path: string) {
      return requestJson<SharedNote>('GET', `${root}/notes/${escapePath(path)}`)
    },
  }
}

export function createTeamApi(slug: string) {
  const root = `/teams/${slug}`

  return {
    getTeam() {
      return requestJson<Team>('GET', root)
    },
    renameTeam(name: string) {
      return requestWithoutResult('PUT', root, { name })
    },
    deleteTeam() {
      return requestWithoutResult('DELETE', root)
    },
    getMembers() {
      return requestJson<TeamMember[]>('GET', `${root}/members`)
    },
    setMember(email: string, isOwner: boolean) {
      return requestWithoutResult('POST', `${root}/members`, { email, isOwner })
    },
    deleteMember(userId: string) {
      return requestWithoutResult('DELETE', `${root}/members/${userId}`)
    },
    addInvite(isOwner: boolean) {
      return requestJson<{ invite: string }>('POST', `${root}/invites`, { isOwner })
    },

    getTemplates() {
      return requestJson<Template[]>('GET', `${root}/templates`)
    },
    addTemplate(name: string, file: Blob) {
      return requestWithoutResult('POST', `${root}/templates?name=${encodeURIComponent(name)}`, file)
    },
    downloadTemplate(id: string) {
      return download('GET', `${root}/templates/${id}`)
    },
    deleteTemplate(id: string) {
      return requestWithoutResult('DELETE', `${root}/templates/${id}`)
    },
  }
}

const RECONNECT_DELAY_MS = 5000

export function createSpaceApi(slug: string) {
  const root = `/spaces/${slug}`

  return {
    getSpace() {
      return requestJson<Space>('GET', root)
    },
    /** With another team, the space moves there. */
    updateSpace(changes: { name: string; team: string; teamRole: Role }) {
      return requestWithoutResult('PUT', root, changes)
    },
    deleteSpace() {
      return requestWithoutResult('DELETE', root)
    },

    getMembers() {
      return requestJson<Member[]>('GET', `${root}/members`)
    },
    setMember(email: string, role: Role) {
      return requestWithoutResult('POST', `${root}/members`, { email, role })
    },
    deleteMember(userId: string) {
      return requestWithoutResult('DELETE', `${root}/members/${userId}`)
    },
    addInvite(role: Role) {
      return requestJson<{ invite: string }>('POST', `${root}/invites`, { role })
    },

    getNotes() {
      return requestJson<NoteSummary[]>('GET', `${root}/notes`)
    },
    getNote(path: string) {
      return requestJson<Note>('GET', `${root}/notes/${escapePath(path)}`)
    },
    /** `baseVersion` is 0 for a new page. */
    saveNote(path: string, text: string, baseVersion: number) {
      return requestJson<{ version: number }>('PUT', `${root}/notes/${escapePath(path)}`, { text, baseVersion })
    },
    deleteNote(path: string) {
      return requestWithoutResult('DELETE', `${root}/notes/${escapePath(path)}`)
    },
    move(from: string, to: string) {
      return requestWithoutResult('POST', `${root}/move`, { from, to })
    },
    getVersions(path: string) {
      return requestJson<Version[]>('GET', `${root}/versions/${escapePath(path)}`)
    },
    getVersionText(path: string, version: number) {
      return requestJson<{ text: string }>('GET', `${root}/version/${version}/${escapePath(path)}`)
    },
    getTemplates() {
      return requestJson<Template[]>('GET', `${root}/templates`)
    },
    /** Without a template id, the default template is used. */
    downloadWordDocument(path: string, template: string | undefined, fields: Record<string, string>) {
      return download('POST', `${root}/export/${escapePath(path)}`, { template, fields })
    },

    /** Downloads markdown files. The empty folder is the whole space. */
    downloadZip(folder: string) {
      return download('GET', `${root}/archive?folder=${encodeURIComponent(folder)}`)
    },
    /** `file` is a markdown file or a zip. */
    importFile(folder: string, file: File) {
      const query = `name=${encodeURIComponent(file.name)}&folder=${encodeURIComponent(folder)}`
      return requestJson<ImportResult>('POST', `${root}/archive?${query}`, file)
    },

    getTrash() {
      return requestJson<DeletedNote[]>('GET', `${root}/trash`)
    },
    restoreNote(id: string) {
      return requestJson<{ path: string }>('POST', `${root}/trash/${id}/restore`, {})
    },

    getFiles() {
      return requestJson<{ path: string }[]>('GET', `${root}/files`)
    },
    /** Returns the path of the file, which gets a number when `path` is taken. */
    uploadFile(path: string, file: Blob) {
      return requestJson<{ path: string }>('POST', `${root}/files/${escapePath(path)}`, file)
    },

    getShareLinks() {
      return requestJson<ShareLink[]>('GET', `${root}/share-links`)
    },
    /** Without `hours` the link never expires. */
    addShareLink(path: string, hours: number | undefined) {
      return requestJson<ShareLink>('POST', `${root}/share-links`, { path, hours })
    },
    deleteShareLink(id: string) {
      return requestWithoutResult('DELETE', `${root}/share-links/${id}`)
    },

    getComments(path: string) {
      return requestJson<Comment[]>('GET', `${root}/comments?path=${encodeURIComponent(path)}`)
    },
    addComment(path: string, comment: { text: string; replyTo?: string }) {
      return requestJson<{ id: string }>('POST', `${root}/comments?path=${encodeURIComponent(path)}`, comment)
    },
    setCommentResolved(path: string, id: string, resolved: boolean) {
      return requestWithoutResult('PATCH', `${root}/comments/${id}?path=${encodeURIComponent(path)}`, { resolved })
    },
    deleteComment(path: string, id: string) {
      return requestWithoutResult('DELETE', `${root}/comments/${id}?path=${encodeURIComponent(path)}`)
    },

    getGitConnections() {
      return requestJson<GitConnection[]>('GET', `${root}/git`)
    },
    getAllowedGitAddresses() {
      return requestJson<string[]>('GET', `${root}/git/allowed-addresses`)
    },
    /** `branch` defaults to the default branch of the repository. */
    connectRepository(connection: {
      folder: string
      address: string
      repositoryFolder: string
      branch: string
      isMainReadOnly: boolean
      commitMessage: string
      /** Moves the pages that are in the folder to the trash. */
      isReplacingPages: boolean
    }) {
      return requestWithoutResult('POST', `${root}/git`, connection)
    },
    changeConnection(connectionId: string, settings: { isMainReadOnly: boolean; commitMessage: string }) {
      return requestWithoutResult('PUT', `${root}/git/${connectionId}`, settings)
    },
    disconnectRepository(connectionId: string) {
      return requestWithoutResult('DELETE', `${root}/git/${connectionId}`)
    },
    getBranchNames(connectionId: string) {
      return requestJson<string[]>('GET', `${root}/git/${connectionId}/branch-names`)
    },
    /** A new branch starts at the last commit of the main branch. */
    openBranch(connectionId: string, name: string, isNew: boolean) {
      return requestJson<{ id: string }>('POST', `${root}/git/${connectionId}/branches`, { name, isNew })
    },
    /** Removes the branch from Kribble, but not from git. */
    closeBranch(branchId: string) {
      return requestWithoutResult('DELETE', `${root}/git/branches/${branchId}`)
    },
    fetchBranch(branchId: string) {
      return requestWithoutResult('POST', `${root}/git/branches/${branchId}/fetch`, {})
    },
    getGitConflict(branchId: string, path: string) {
      const address = `${root}/git/branches/${branchId}/conflicts/${escapePath(path)}`
      return requestJson<{ base: string; mine: string; theirs: string; version: number }>('GET', address)
    },
    resolveGitConflict(branchId: string, resolved: { path: string; text: string; baseVersion: number }) {
      return requestWithoutResult('POST', `${root}/git/branches/${branchId}/resolve`, resolved)
    },

    getSites() {
      return requestJson<SiteList>('GET', `${root}/sites`)
    },
    addSite(site: NewSite) {
      return requestJson<Site>('POST', `${root}/sites`, site)
    },
    updateSite(id: string, changes: SiteChanges) {
      return requestWithoutResult('PUT', `${root}/sites/${id}`, changes)
    },
    buildSite(id: string) {
      return requestWithoutResult('POST', `${root}/sites/${id}/build`, {})
    },
    deleteSite(id: string) {
      return requestWithoutResult('DELETE', `${root}/sites/${id}`)
    },

    /** Returns a function that stops listening. */
    listenToEvents(listener: SpaceEventListener) {
      let source: EventSource | null = null
      let reconnectTimer: ReturnType<typeof setTimeout> | undefined

      function connect() {
        source = new EventSource(`/api${root}/live`)
        source.addEventListener('ready', () => listener.onConnect())
        source.addEventListener('note', (event) => {
          listener.onNoteChanged(JSON.parse(event.data as string) as NoteChanged)
        })
        // The browser reconnects by itself, but not after an error response, such as from a proxy
        // while the server starts.
        source.addEventListener('error', () => {
          if (source?.readyState !== EventSource.CLOSED) return
          disconnect()
          reconnectTimer = setTimeout(updateConnection, RECONNECT_DELAY_MS)
        })
      }

      function disconnect() {
        clearTimeout(reconnectTimer)
        source?.close()
        source = null
      }

      // Only in visible tabs. Without HTTPS a browser has six connections for all tabs together, so
      // background tabs could leave none for the visible one.
      function updateConnection() {
        if (document.hidden) disconnect()
        else if (!source) connect()
      }

      updateConnection()
      document.addEventListener('visibilitychange', updateConnection)
      return () => {
        document.removeEventListener('visibilitychange', updateConnection)
        disconnect()
      }
    },
  }
}

export interface SpaceEventListener {
  /** Called on every connection and reconnection. Changes may have been missed before. */
  onConnect(): void
  onNoteChanged(change: NoteChanged): void
}

export type SpaceApi = ReturnType<typeof createSpaceApi>
