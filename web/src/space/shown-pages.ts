import { type ComputedRef, inject, type InjectionKey, reactive, type Ref, watch } from 'vue'
import type { NoteSummary } from '../api'
import { getFolderChain, type TreeEntry } from './tree'

/** The pages of the open space, or those of a share link. For components that show both. */
export interface ShownPages {
  notes: Readonly<Ref<NoteSummary[]>>
  /** The path of the open page or folder. For a folder with its own page, the path of that page. */
  currentPath: ComputedRef<string>
  /** The folders that are open in the sidebar. */
  openFolders: Set<string>
  isFolderPage(path: string): boolean
  getPageAddress(path: string): string
}

export const shownPagesKey: InjectionKey<ShownPages> = Symbol('shown pages')

export function useShownPages() {
  const pages = inject(shownPagesKey)
  if (!pages) throw new Error('This has to be inside SpaceScreen.vue or SharedScreen.vue')
  return pages
}

/** Opens the folders around the current path. Only once for a path, so that the user can fold them afterwards. */
export function createOpenFolders(currentPath: ComputedRef<string>, tree: ComputedRef<TreeEntry>) {
  const openFolders = reactive(new Set<string>())
  /** The last path whose folders were opened. */
  let shownPath = ''

  watch([currentPath, tree], () => {
    const folders = getFolderChain(tree.value, currentPath.value)
    if (folders.length === 0 || currentPath.value === shownPath) return
    shownPath = currentPath.value
    for (const folder of folders) openFolders.add(folder.path)
  }, { immediate: true })

  return openFolders
}
