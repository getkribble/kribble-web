<script setup lang="ts">
// Resolves an address to a page or a folder. A folder with its own text opens that page, and any
// other folder shows its content.
import { computed, shallowRef, watch } from 'vue'
import { useRoute } from 'vue-router'
import type { Note } from '../api'
import { getErrorMessage, isNotFound } from '../errors'
import { escapePath, getFolder } from '../paths'
import { router } from '../router'
import { restoreScrollPosition } from '../scroll'
import { addRecentPage, removeRecentPage } from '../search/recent-pages'
import { useSpace } from '../space/space'
import { findFolder } from '../space/tree'
import FolderWithoutText from './FolderWithoutText.vue'
import OpenPage from './OpenPage.vue'
import { getUnsavedDraft, isNewPage } from './unsaved-drafts'

const NOT_FOUND_MESSAGE = 'Page not found. It may have been moved or deleted.'

const props = defineProps<{ path: string }>()
const space = useSpace()
const route = useRoute()

type Screen =
  /** A new number creates a new OpenPage. A page that is only moved keeps its number. */
  | { kind: 'page'; note: Note; number: number }
  | { kind: 'folder' }
  | { kind: 'error'; message: string }

let lastPageNumber = 0
/** Null until the first page has loaded. */
const screen = shallowRef<Screen | null>(null)

/** The open folder when it has no text. Undefined for a page, and for an unknown address. */
const folder = computed(() => {
  const path = space.currentPath.value
  const isFolder = !path.endsWith('.md') || space.isFolderPage(path)
  if (!isFolder) return undefined
  const openFolder = findFolder(space.tree.value, path.endsWith('.md') ? getFolder(path) : path)
  return openFolder?.hasText ? undefined : openFolder
})

watch([() => props.path, () => route.query.edit], async () => {
  const screenBefore = screen.value
  await load()
  if (screen.value !== screenBefore) await restoreScrollPosition()
}, { immediate: true })

// The list of pages may load later, or the page may be created later.
watch(space.notes, async () => {
  if (screen.value?.kind !== 'page') await load()
})

async function load() {
  const path = space.currentPath.value
  // The page of a folder may not exist yet while its first text is written.
  const pagePath = path.endsWith('.md') ? path : space.getFolderPage(path)
  if (screen.value?.kind === 'page' && screen.value.note.path === pagePath) return
  if (isOnlyOnMainBranch(path)) {
    await router.replace({ path: `/s/${space.mainSlug.value}/${escapePath(props.path)}`, hash: route.hash })
    return
  }

  if (isNewPage(path)) {
    if (getUnsavedDraft(space.slug, path)) showNote({ path, text: '', version: 0, title: '', updatedAt: '' })
    else showError('This page was never saved, and this browser has no draft of it.')
  } else if (folder.value && !isBeingWritten(pagePath)) {
    screen.value = { kind: 'folder' }
  } else if (folder.value && !folder.value.page) {
    const title = folder.value.title || space.details.value!.name
    showNote({ path: pagePath, text: `# ${title}\n`, version: 0, title, updatedAt: '' })
  } else if (path.endsWith('.md')) {
    await loadNote(path)
  } else {
    showError(NOT_FOUND_MESSAGE)
  }
}

/** A git branch has only the connected folder. Links to the rest of the space leave the branch. */
function isOnlyOnMainBranch(path: string) {
  const isBranch = space.mainSlug.value !== space.slug
  return isBranch && path !== '' && !space.git.findOpenBranch(path)
}

/** True while a folder gets its first text, or has an unsaved draft of it. */
function isBeingWritten(path: string) {
  return Boolean(route.query.edit) || getUnsavedDraft(space.slug, path) !== null
}

async function loadNote(path: string) {
  try {
    // The previous page stays until this one has loaded, to avoid an empty screen.
    const loadedNote = space.getCachedNote(path) ?? (await space.loadNote(path))
    if (path !== space.currentPath.value) return // another page was opened meanwhile
    showNote(loadedNote)
    addToRecentPages(path, loadedNote.title)
    await useFolderAddress(path)
  } catch (error) {
    if (path !== space.currentPath.value) return
    showError(isNotFound(error) ? NOT_FOUND_MESSAGE : getErrorMessage(error))
  }
}

/** A link to a folder's README.md may have its own address. Only the open space knows that it is the folder's page. */
async function useFolderAddress(path: string) {
  const address = space.getPageAddress(path)
  if (route.path === router.resolve(address).path) return
  await router.replace({ path: address, query: route.query, hash: route.hash })
}

function showNote(note: Note) {
  screen.value = { kind: 'page', note, number: ++lastPageNumber }
}

function showError(message: string) {
  screen.value = { kind: 'error', message }
}

/** Shows the content of a folder that still has no text. */
function onCancelEditing() {
  if (folder.value) screen.value = { kind: 'folder' }
}

function onPathChange({ note, number }: { note: Note; number: number }, newPath: string) {
  if (!isNewPage(note.path)) removeRecentPage(space.slug, note.path)
  screen.value = { kind: 'page', note: { ...note, path: newPath }, number }

  addToRecentPages(newPath, findSummary(newPath)?.title ?? newPath)
  void router.replace(space.getPageAddress(newPath))
}

function addToRecentPages(path: string, title: string) {
  addRecentPage({ space: space.slug, path, title })
}

function findSummary(path: string) {
  return space.notes.value.find((summary) => summary.path === path)
}
</script>

<template>
  <OpenPage
    v-if="screen?.kind === 'page'"
    :key="screen.number"
    :note="screen.note"
    @path-change="onPathChange(screen, $event)"
    @cancel="onCancelEditing"
  />
  <FolderWithoutText v-else-if="screen?.kind === 'folder' && folder" :key="folder.path" :folder="folder" />
  <p v-else-if="screen?.kind === 'error'" class="not-found subtitle">{{ screen.message }}</p>
</template>

<style scoped>
.not-found { max-width: var(--page-width); margin: 3rem auto; padding: 0 1.5rem; }
</style>
