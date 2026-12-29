<script setup lang="ts">
import { FilePlus, FileText, Folder, FolderPlus } from '@lucide/vue'
import { inject } from 'vue'
import { formatCount, formatTimeAgo } from '../format'
import { useShownPages } from '../space/shown-pages'
import { spaceKey } from '../space/space'
import type { TreeEntry } from '../space/tree'
import { openMenu } from '../ui/open-menu'
import { addFolder, addPage } from './page-actions'
import { getPageMenu } from './page-menu'
import { isNewPage } from './unsaved-drafts'

defineProps<{ folder: TreeEntry }>()
const { getPageAddress } = useShownPages()
/** Null for the pages of a share link, which can only be read. */
const space = inject(spaceKey, null)

function getDetails(entry: TreeEntry) {
  if (entry.isFolder) return formatCount(entry.children.length, 'item')
  if (isNewPage(entry.path)) return 'Not saved yet'
  return formatTimeAgo(entry.updatedAt)
}
</script>

<template>
  <section class="contents">
    <header class="row">
      <h2 class="label grow">Contents</h2>
      <template v-if="space?.canWriteTo(folder.path)">
        <button class="bare" title="New page (N)" @click="addPage(space, folder.path)"><FilePlus class="icon" />New page</button>
        <button class="bare" @click="addFolder(space, folder.path)"><FolderPlus class="icon" />New folder</button>
      </template>
    </header>
    <ul v-if="folder.children.length > 0" class="rows">
      <li v-for="entry in folder.children" :key="entry.path" @contextmenu="space && openMenu($event, getPageMenu(space, entry))">
        <RouterLink :to="getPageAddress(entry.page ?? entry.path)" class="entry">
          <Folder v-if="entry.isFolder" class="icon" />
          <FileText v-else class="icon" />
          <span class="name name-lines" :title="entry.title">{{ entry.title }}</span>
          <span class="about truncate">{{ entry.description }}</span>
          <span class="meta">{{ getDetails(entry) }}</span>
        </RouterLink>
      </li>
    </ul>
    <p v-else class="empty quiet">No pages yet.</p>
  </section>
</template>

<style scoped>
.contents { margin-top: 2.5rem; }
header { gap: 0; min-height: 2rem; }
.label { margin: 0; }

.entry {
  display: flex;
  align-items: center;
  gap: 0.75rem;
  padding: 0.65rem 0.5rem;
  border-radius: 0.5rem;
}

.entry:hover { background: var(--hover); }
.entry .icon { opacity: 0.5; }
.name { font-size: 13.5px; font-weight: 500; }

.about {
  flex: 1 1 0;
  min-width: 0;
  font-size: 13px;
  color: var(--text-faint);
}

.entry .meta { flex: none; }
.empty { padding: 2.5rem 0; border-top: 1px solid var(--line); text-align: center; }

@media (pointer: coarse) {
  .name { font-size: 16px; }
}
</style>
