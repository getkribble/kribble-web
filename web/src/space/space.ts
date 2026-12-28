import { computed, inject, type InjectionKey, onScopeDispose, reactive, ref, shallowRef, watch } from 'vue'
import { useRoute } from 'vue-router'
import { createSpaceApi, type Note, type NoteSummary, type Space, type SpaceEventListener } from '../api'
import type { LinkTarget } from '../editor/link-completion'
import { findFolderPage, getPageInfo, isFolderPage } from '../engine'
import { getErrorMessage, isConflict } from '../errors'
import { createGitState } from '../git/git-state'
import { getNewPages, isNewPage, loadNewPages } from '../page/unsaved-drafts'
import { escapePath, getFolder, getPageAddress, getPageLocation, getRelativePath, joinPath, toFileName } from '../paths'
import { showTeam } from '../teams/teams-and-spaces'
import { buildTree, getFolderChain } from './tree'

/** Moving a folder sends many events at once, which share one reload. */
const RELOAD_DELAY_MS = 150

/** How many file names are tried before a conflict is an error. */
const MAX_FILE_NUMBER = 100

export function createSpaceState(slug: string) {
  const spaceApi = createSpaceApi(slug)
  const details = shallowRef<Space | null>(null)
  /** The pages on the server. */
  const notes = shallowRef<NoteSummary[]>([])
  const files = shallowRef<string[]>([])
  const git = createGitState(slug, spaceApi)
  const errorMessage = ref('')

  let lastLoad = Promise.resolve()

  /** Waits for a running load, so that an older answer never replaces a newer one. */
  function load() {
    lastLoad = lastLoad.then(loadEverything)
    return lastLoad
  }

  async function loadEverything() {
    try {
      const [newDetails, newNotes, newFiles] = await Promise.all([
        spaceApi.getSpace(),
        spaceApi.getNotes(),
        spaceApi.getFiles(),
        git.load(),
      ])
      notes.value = newNotes
      files.value = newFiles.map((file) => file.path)
      details.value = newDetails
      errorMessage.value = ''
      await showTeam(newDetails.team) // after a link into another team
    } catch (error) {
      // An open space stays open, because it may have unsaved changes. It loads again when the live
      // connection is back.
      const isOpen = details.value !== null
      if (!isOpen) errorMessage.value = getErrorMessage(error)
    }
  }

  // ---- pages ----

  loadNewPages(slug)
  /** The pages on the server, and the new ones in this browser. */
  const pages = computed(() => [...notes.value, ...getNewPages(slug)])
  const pagePaths = computed(() => new Set(pages.value.map((page) => page.path)))
  const tree = computed(() => buildTree(pages.value))

  const route = useRoute()
  /** The path of the open page or folder. For a folder with its own page, the path of that page. */
  const currentPath = computed(() => getPathOfAddress(String(route.params.path ?? '')))

  function getPathOfAddress(address: string) {
    if (address && !address.endsWith('/') && hasPage(`${address}.md`)) return `${address}.md`

    const folder = address.replace(/\/$/, '')
    return findFolderPage(folder, hasPage) ?? folder
  }

  const canWrite = computed(() => details.value?.role === 'writer' || details.value?.role === 'owner')

  /** False for pages and folders on a read-only git branch. */
  function canWriteTo(path: string) {
    return canWrite.value && !git.findOpenBranch(path)?.branch.isReadOnly
  }

  function hasPage(path: string) {
    return isNewPage(path) || pagePaths.value.has(path)
  }

  /** The path of a folder's own page, or of a new one: in repositories README.md, which git hosts show too. */
  function getFolderPage(folder: string) {
    return findFolderPage(folder, hasPage) ?? joinPath(folder, git.findOpenBranch(folder) ? 'README.md' : 'index.md')
  }

  /** The addresses are relative to the page. */
  function getLinkTargets(fromPath: string): LinkTarget[] {
    const otherNotes = notes.value.filter((note) => note.path !== fromPath)
    return [
      ...otherNotes.map((note) => ({ relativePath: getRelativePath(fromPath, note.path), title: note.title })),
      ...files.value.map((file) => ({ relativePath: getRelativePath(fromPath, file), title: '' })),
    ]
  }

  // ---- the folders in the sidebar ----

  const openFolders = reactive(new Set<string>())
  /** The last path whose folders were opened. */
  let shownPath = ''

  // Folders open only once for a path, so that the user can fold them afterwards.
  watch([currentPath, tree], () => {
    const folders = getFolderChain(tree.value, currentPath.value)
    if (folders.length === 0 || currentPath.value === shownPath) return
    shownPath = currentPath.value
    for (const folder of folders) openFolders.add(folder.path)
  }, { immediate: true })

  // ---- the pages that were open before ----

  const noteCache = new Map<string, Note>()

  /**
   * A page that was open before, unless it has changed. Back needs it at once, because phones show the screen
   * that was left until the page is there.
   */
  function getCachedNote(path: string) {
    const cached = noteCache.get(path)
    if (!cached) return null
    const isCurrent = notes.value.some((note) => note.path === path && note.version === cached.version)
    return isCurrent ? cached : null
  }

  async function loadNote(path: string) {
    const note = await spaceApi.getNote(path)
    noteCache.set(path, note)
    return note
  }

  // ---- file names from titles ----

  /** The file is named after the page's title: Plan.md, or Plan 2.md when that is taken. */
  async function saveNewNote(folder: string, text: string) {
    for (let number = 1; ; number++) {
      const path = getNumberedPath(folder, text, number)
      if (isTaken(path)) continue

      try {
        const { version } = await spaceApi.saveNote(path, text, 0)
        await load()
        return { path, version }
      } catch (error) {
        // Another user may have taken the path meanwhile.
        if (!isConflict(error) || number >= MAX_FILE_NUMBER) throw error
      }
    }
  }

  /** Names the file in the same way. Returns the new path. */
  async function renameNoteToTitle(from: string, text: string) {
    for (let number = 1; ; number++) {
      const path = getNumberedPath(getFolder(from), text, number)
      if (isTaken(path)) continue

      try {
        await spaceApi.move(from, path)
        await load()
        return path
      } catch (error) {
        if (!isConflict(error) || number >= MAX_FILE_NUMBER) throw error
      }
    }
  }

  function getNumberedPath(folder: string, text: string, number: number) {
    const name = toFileName(getPageInfo(text, 'Untitled.md').title)
    return joinPath(folder, number === 1 ? `${name}.md` : `${name} ${number}.md`)
  }

  function isTaken(path: string) {
    return notes.value.some((note) => note.path.toLowerCase() === path.toLowerCase())
  }

  // ---- live events ----

  const listeners = new Set<SpaceEventListener>()

  /** Calls the listener for every event, until the calling component is unmounted. */
  function listenToEvents(listener: SpaceEventListener) {
    listeners.add(listener)
    onScopeDispose(() => listeners.delete(listener))
  }

  let reloadTimer: ReturnType<typeof setTimeout> | undefined
  function scheduleReload() {
    clearTimeout(reloadTimer)
    reloadTimer = setTimeout(() => void load(), RELOAD_DELAY_MS)
  }

  const stopListening = spaceApi.listenToEvents({
    onConnect() {
      for (const listener of listeners) listener.onConnect()
      scheduleReload()
    },
    onNoteChanged(change) {
      for (const listener of listeners) listener.onNoteChanged(change)
      scheduleReload()
    },
  })
  onScopeDispose(stopListening)

  return {
    slug,
    api: spaceApi,
    details,
    /** For the whole space. Single pages can still be read-only: see canWriteTo. */
    canWrite,
    canWriteTo,
    isOwner: computed(() => details.value?.role === 'owner'),
    /** The slug for data shared with the space of the main branch, such as its members. */
    mainSlug: computed(() => details.value?.parent ?? slug),
    /** The folder for new pages: the top, or the connected folder on a git branch. */
    topFolder: computed(() => (details.value?.parent ? git.openBranches.value[0]?.connection.folder ?? '' : '')),
    errorMessage,
    load,
    git,

    notes,
    pages,
    tree,
    openFolders,
    currentPath,
    getLinkTargets,
    getFolderPage,
    isFolderPage: (path: string) => isFolderPage(path, hasPage),
    getPageAddress: (path: string) => getPageAddress(slug, path, isFolderPage(path, hasPage)),
    getPageLocation: (path: string) => getPageLocation(slug, path),
    getFileAddress: (path: string) => getPageLocation(slug, path).filesAddress + escapePath(path),

    getCachedNote,
    loadNote,
    saveNewNote,
    renameNoteToTitle,
    listenToEvents,
  }
}

export type SpaceState = ReturnType<typeof createSpaceState>
export const spaceKey: InjectionKey<SpaceState> = Symbol('space')

/** For components inside Space.vue. */
export function useSpace() {
  const space = inject(spaceKey)
  if (!space) throw new Error('This has to be inside Space.vue')
  return space
}
