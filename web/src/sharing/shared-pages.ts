import { computed, ref, shallowRef } from 'vue'
import { useRoute } from 'vue-router'
import { createSharedApi, type SharedContent } from '../api'
import { isFolderPage, type PageLocation } from '../engine'
import { getErrorMessage } from '../errors'
import { escapePath, getAddressPath, getFolder } from '../paths'
import { createOpenFolders } from '../space/shown-pages'
import { buildTree, findFolder, getPathOfAddress } from '../space/tree'

export function createSharedPages(secret: string) {
  const sharedApi = createSharedApi(secret)
  const rootAddress = `/shared/${encodeURIComponent(secret)}/`
  const content = shallowRef<SharedContent | null>(null)
  const errorMessage = ref('')

  async function load() {
    try {
      content.value = await sharedApi.getContent()
    } catch (error) {
      errorMessage.value = getErrorMessage(error)
    }
  }

  const notes = computed(() => content.value?.notes ?? [])
  const pagePaths = computed(() => new Set(notes.value.map((note) => note.path)))
  const hasPage = (path: string) => pagePaths.value.has(path)
  const tree = computed(() => buildTree(notes.value))

  /** The shared folder or space. Null when a single page is shared. */
  const topFolder = computed(() => {
    if (!content.value) return null
    const { path, name } = content.value
    const folder = findFolder(tree.value, path)
    if (!folder) return null
    // The page of a space has its own title.
    return path === '' ? { ...folder, title: name } : folder
  })

  const route = useRoute()
  const currentPath = computed(() => {
    const address = String(route.params.path ?? '')
    if (address) return getPathOfAddress(address, hasPage)

    const sharedPath = content.value?.path ?? ''
    if (!topFolder.value) return sharedPath
    return getPathOfAddress(sharedPath && `${sharedPath}/`, hasPage)
  })

  /** The folder at a path, or whose page is at the path. */
  function findOpenFolder(path: string) {
    const isPage = path.endsWith('.md')
    if (!topFolder.value || (isPage && !isFolderPage(path, hasPage))) return null
    return findFolder(topFolder.value, isPage ? getFolder(path) : path) ?? null
  }

  function getPageLocation(path: string): PageLocation {
    return { path, pagesAddress: rootAddress, filesAddress: `/api${rootAddress}files/` }
  }

  return {
    content,
    errorMessage,
    load,
    loadNote: (path: string) => sharedApi.getNote(path),
    notes,
    topFolder,
    currentPath,
    openFolders: createOpenFolders(currentPath, tree),
    findOpenFolder,
    getPageLocation,
    isFolderPage: (path: string) => isFolderPage(path, hasPage),
    getPageAddress: (path: string) => rootAddress + escapePath(getAddressPath(path, isFolderPage(path, hasPage))),
  }
}
