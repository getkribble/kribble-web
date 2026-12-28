<script setup lang="ts">
// OpenPage shows folders with a text.
import { computed } from 'vue'
import { formatCount, formatTimeAgo } from '../format'
import BranchMenuButton from '../git/BranchMenuButton.vue'
import { isInFolder } from '../paths'
import RecentChanges from '../space/RecentChanges.vue'
import { useSpace } from '../space/space'
import type { TreeEntry } from '../space/tree'
import { openMenu } from '../ui/open-menu'
import FolderContents from './FolderContents.vue'
import { openFolderText } from './page-actions'
import { getPageMenu } from './page-menu'
import PageToolbar from './PageToolbar.vue'

const props = defineProps<{ folder: TreeEntry }>()
const space = useSpace()

const title = computed(() => props.folder.title || space.details.value!.name)
/** Includes the pages in subfolders. */
const pages = computed(() => space.notes.value.filter((note) => isInFolder(note.path, props.folder.path)))
const lastChange = computed(() => pages.value.map((page) => page.updatedAt).sort().at(-1))
</script>

<template>
  <PageToolbar
    :can-edit="space.canWriteTo(folder.path)"
    @edit="openFolderText(space, folder.path)"
    @open-menu="openMenu($event, getPageMenu(space, folder))"
  />
  <div class="note">
    <div class="column">
      <p class="meta facts">
        <span>{{ formatCount(pages.length, 'page') }}</span>
        <span v-if="lastChange"><i>Changed</i> {{ formatTimeAgo(lastChange) }}</span>
        <BranchMenuButton :path="folder.path" />
      </p>
      <div class="page"><h1>{{ title }}</h1></div>
      <FolderContents :folder="folder" />
    </div>
    <aside><RecentChanges :folder="folder.path" /></aside>
  </div>
</template>

<style scoped src="./page-layout.css"></style>
