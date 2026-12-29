<script setup lang="ts">
import { Moon, Sun } from '@lucide/vue'
import { computed, onMounted, provide, shallowRef, useTemplateRef, watch } from 'vue'
import type { SharedNote } from '../api'
import { type PageHeading, renderPage } from '../engine'
import { getErrorMessage } from '../errors'
import { formatTimeAgo } from '../format'
import AppLayout, { type Crumb } from '../layout/AppLayout.vue'
import FolderContents from '../page/FolderContents.vue'
import FolderWithoutText from '../page/FolderWithoutText.vue'
import Outline from '../page/Outline.vue'
import { getLineAt } from '../page/page-place'
import ReadingTime from '../page/ReadingTime.vue'
import RenderedPage from '../page/RenderedPage.vue'
import { restoreScrollPosition } from '../scroll'
import RecentChanges from '../space/RecentChanges.vue'
import { shownPagesKey } from '../space/shown-pages'
import { getFolderChain, type TreeEntry } from '../space/tree'
import { isDark, theme } from '../theme'
import { createSharedPages } from './shared-pages'
import SharedSidebar from './SharedSidebar.vue'

const props = defineProps<{ secret: string }>()

const pages = createSharedPages(props.secret)
const { content, topFolder, currentPath } = pages
provide(shownPagesKey, pages)
onMounted(pages.load)

type Screen =
  | { kind: 'page'; note: SharedNote; folder: TreeEntry | null }
  | { kind: 'folder'; folder: TreeEntry }
  | { kind: 'error'; message: string }

/** Null until the first page has loaded. The open page stays until the next one has loaded. */
const screen = shallowRef<Screen | null>(null)

watch([content, currentPath], async () => {
  if (!content.value) return
  const path = currentPath.value
  const newScreen = await loadScreen(path)
  if (path !== currentPath.value) return // another page was opened meanwhile
  screen.value = newScreen
  await restoreScrollPosition()
})

async function loadScreen(path: string): Promise<Screen> {
  const folder = pages.findOpenFolder(path)
  if (folder && !path.endsWith('.md')) return { kind: 'folder', folder }
  if (!folder && !path.endsWith('.md')) return { kind: 'error', message: 'This page isn’t shared.' }
  try {
    return { kind: 'page', note: await pages.loadNote(path), folder }
  } catch (error) {
    return { kind: 'error', message: getErrorMessage(error) }
  }
}

const renderedPage = computed(() => {
  if (screen.value?.kind !== 'page') return null
  const { text, path } = screen.value.note
  return renderPage(text, pages.getPageLocation(path))
})

const crumbs = computed<Crumb[]>(() => {
  if (!content.value) return []
  if (!topFolder.value) return [{ text: content.value.notes[0]?.title ?? content.value.name }]

  const folders = [topFolder.value, ...getFolderChain(topFolder.value, currentPath.value)]
  const folderCrumbs = folders.map((folder) => ({
    text: folder.title,
    address: pages.getPageAddress(folder.page ?? folder.path),
  }))
  const page = folders.at(-1)!.children.find((entry) => !entry.isFolder && entry.path === currentPath.value)
  return page ? [...folderCrumbs, { text: page.title }] : folderCrumbs
})

const column = useTemplateRef<HTMLElement>('column')
const pageBody = useTemplateRef<InstanceType<typeof RenderedPage>>('pageBody')

function getOpenLineAt(top: number) {
  const page = column.value?.querySelector(':scope > .page')
  return page ? getLineAt(page, top) : 0
}

function openHeading(heading: PageHeading) {
  location.hash = heading.id
  pageBody.value?.showHeadingInAddress() // also when it was in the address already
}
</script>

<template>
  <div v-if="pages.errorMessage.value" class="not-found">
    <h1 class="title">Link not available</h1>
    <p class="subtitle">{{ pages.errorMessage.value }}</p>
  </div>
  <AppLayout v-else :crumbs="crumbs" :has-sidebar="topFolder !== null">
    <template #sidebar><SharedSidebar v-if="topFolder" :folder="topFolder" /></template>
    <template #person>
      <span class="read-only meta">Read-only</span>
      <button
        class="bare square"
        :title="isDark ? 'Light mode' : 'Dark mode'"
        @click="theme = isDark ? 'light' : 'dark'"
      >
        <Sun v-if="isDark" class="icon" /><Moon v-else class="icon" />
      </button>
    </template>

    <p v-if="screen?.kind === 'error'" class="page-error subtitle">{{ screen.message }}</p>
    <FolderWithoutText v-else-if="screen?.kind === 'folder'" :key="screen.folder.path" :folder="screen.folder" />
    <div v-else-if="screen && renderedPage" class="note">
      <div ref="column" class="column">
        <p class="meta facts">
          <span><i>Saved</i> {{ formatTimeAgo(screen.note.updatedAt) }}</span>
          <ReadingTime :text="screen.note.text" />
        </p>
        <RenderedPage
          :key="screen.note.path"
          ref="pageBody"
          :html="renderedPage.html"
          :pages-address="pages.getPageLocation(screen.note.path).pagesAddress"
          :can-edit="false"
        />
        <FolderContents v-if="screen.folder" :folder="screen.folder" />
      </div>
      <aside>
        <div class="beside">
          <Outline :headings="renderedPage.info.headings" :get-line-at="getOpenLineAt" @open="openHeading" />
          <RecentChanges v-if="screen.folder" :folder="screen.folder.path" />
        </div>
      </aside>
    </div>
  </AppLayout>
</template>

<style scoped src="../page/page-layout.css"></style>
<style scoped>
.not-found { max-width: 34rem; margin: 20vh auto; padding: 0 1.5rem; }
.not-found .subtitle { margin-top: 0.75rem; }
.page-error { max-width: var(--page-width); margin: 3rem auto; padding: 0 1.5rem; }
.read-only { align-self: center; margin-right: 0.5rem; }
</style>
