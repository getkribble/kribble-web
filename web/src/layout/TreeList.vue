<script setup lang="ts">
import { ChevronRight, FileText, Folder, GitBranch } from '@lucide/vue'
import { inject } from 'vue'
import { getPageMenu } from '../page/page-menu'
import { isNewPage } from '../page/unsaved-drafts'
import { useShownPages } from '../space/shown-pages'
import { spaceKey } from '../space/space'
import type { TreeEntry } from '../space/tree'
import { openMenu } from '../ui/open-menu'
import { canDrag, getDropClass, onDragEnd, onDragLeave, onDragOver, onDragStart, onDrop } from './dragging'

defineProps<{ entries: TreeEntry[] }>()
const { currentPath, openFolders, getPageAddress } = useShownPages()
/** Null for the pages of a share link, which can only be read. */
const space = inject(spaceKey, null)

function toggleFolder(path: string) {
  if (openFolders.has(path)) openFolders.delete(path)
  else openFolders.add(path)
}

/** Opens a folder in the sidebar and on the screen. Another click on it only folds it. */
function onEntryClick(entry: TreeEntry) {
  if (!entry.isFolder) return
  if (isCurrent(entry)) toggleFolder(entry.path)
  else openFolders.add(entry.path)
}

function isCurrent(entry: TreeEntry) {
  return currentPath.value === getPath(entry)
}

function getPath(entry: TreeEntry) {
  return entry.page ?? entry.path
}

/** Null for anything but a connected folder. */
function getBranchName(entry: TreeEntry) {
  const openBranch = space?.git.findOpenBranch(entry.path)
  return openBranch?.connection.folder === entry.path ? openBranch.branch.name : null
}
</script>

<template>
  <ul class="tree">
    <li v-for="entry in entries" :key="entry.path">
      <RouterLink
        :to="getPageAddress(getPath(entry))"
        class="side-row"
        :class="[getDropClass(entry), { selected: isCurrent(entry) }]"
        :draggable="space !== null && canDrag(space, entry)"
        @click="onEntryClick(entry)"
        @contextmenu="space && openMenu($event, getPageMenu(space, entry))"
        @dragstart="onDragStart($event, entry)"
        @dragover="space && onDragOver($event, space, entry)"
        @dragleave="onDragLeave"
        @drop="space && onDrop($event, space)"
        @dragend="onDragEnd"
      >
        <button
          v-if="entry.isFolder"
          class="fold"
          :class="{ open: openFolders.has(entry.path) }"
          :aria-label="`Open ${entry.title}`"
          :aria-expanded="openFolders.has(entry.path)"
          @click.prevent.stop="toggleFolder(entry.path)"
        >
          <Folder class="icon" />
          <ChevronRight class="icon small chevron" />
        </button>
        <FileText v-else class="icon" />
        <span class="name-lines grow" :title="entry.title">{{ entry.title }}</span>
        <span v-if="isNewPage(entry.path)" class="meta">New</span>
        <span v-else-if="getBranchName(entry)" class="branch" :title="`Branch: ${getBranchName(entry)}`">
          <GitBranch class="icon tiny" />
        </span>
        <span v-else-if="entry.page && space?.git.waitingPaths.value.has(entry.page)" class="waiting" title="Not in git yet" />
      </RouterLink>
      <Transition name="unfold">
        <div v-if="entry.isFolder && openFolders.has(entry.path)" class="inside">
          <TreeList :entries="entry.children" />
        </div>
      </Transition>
    </li>
  </ul>
</template>

<style scoped>
.tree { position: relative; padding-left: 1rem; }

.tree::before {
  content: '';
  position: absolute;
  inset: 2px auto 2px 15px;
  border-left: 1px solid var(--line);
}

/* A grid row can be animated to the height of its content, unlike a height. */
.inside { display: grid; grid-template: 1fr / minmax(0, 1fr); }
.unfold-enter-active, .unfold-leave-active { transition: grid-template-rows 0.18s ease-out, opacity 0.18s; }
.unfold-enter-active > *, .unfold-leave-active > * { min-height: 0; overflow: hidden; }
.unfold-enter-from, .unfold-leave-to { grid-template-rows: 0fr; opacity: 0; }
.side-row { margin: 1px 0; }

.fold {
  position: relative;
  display: grid;
  place-items: center;
  flex: none;
  width: 1rem;
  height: 1rem;
}

.fold > * { opacity: 0.55; }
.fold .chevron { position: absolute; opacity: 0; transition: rotate 0.15s; }
.fold.open .chevron { rotate: 90deg; }
.side-row:hover .fold > :not(.chevron) { opacity: 0; }
.side-row:hover .chevron { opacity: 0.6; }

.branch { display: grid; flex: none; opacity: 0.45; }
.waiting { flex: none; width: 5px; height: 5px; border-radius: 50%; background: var(--accent); }

.selected .fold > .icon { color: var(--accent-text); }

@media (hover: none) {
  /* Makes the tap area larger than the icon. */
  .fold::after { content: ''; position: absolute; inset: -0.75rem -0.5rem; }
}

@media (pointer: coarse) {
  .fold { width: 1.25rem; height: 1.25rem; }
  .tree::before { left: 17px; }
}
</style>
