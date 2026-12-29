<script setup lang="ts">
import { computed } from 'vue'
import { formatTimeAgo } from '../format'
import { getFolder, isInFolder } from '../paths'
import { useShownPages } from './shown-pages'

const props = defineProps<{
  /** Empty for the whole space. */
  folder: string
}>()
const shownPages = useShownPages()

const MAX_PAGES = 6

const pages = computed(() =>
  shownPages.notes.value
    .filter((note) => isInFolder(note.path, props.folder))
    .sort((a, b) => b.updatedAt.localeCompare(a.updatedAt))
    .slice(0, MAX_PAGES))

/** Relative to `folder`. The page of a folder counts as in the parent folder. */
function getRelativeFolder(pagePath: string) {
  const folder = shownPages.isFolderPage(pagePath) ? getFolder(getFolder(pagePath)) : getFolder(pagePath)
  return folder.slice(props.folder.length).replace(/^\//, '')
}
</script>

<template>
  <section v-if="pages.length > 0">
    <h2 class="label">Recently updated</h2>
    <RouterLink v-for="page in pages" :key="page.path" :to="shownPages.getPageAddress(page.path)">
      <strong class="name-lines" :title="page.title">{{ page.title }}</strong>
      <span class="meta truncate">
        {{ formatTimeAgo(page.updatedAt) }}
        <template v-if="getRelativeFolder(page.path)"> · {{ getRelativeFolder(page.path) }}</template>
      </span>
    </RouterLink>
  </section>
</template>

<style scoped>
a { display: block; margin: 0 -0.6rem; padding: 0.45rem 0.6rem; border-radius: 0.5rem; }
a:hover { background: var(--hover); }
strong { font-size: 13px; font-weight: 500; }
.meta { display: block; }

@media (max-width: 1050px) {
  section { display: none; }
}
</style>
