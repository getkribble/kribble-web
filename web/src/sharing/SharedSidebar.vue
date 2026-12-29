<script setup lang="ts">
import { Folder, LibraryBig } from '@lucide/vue'
import { computed } from 'vue'
import { getNameColour } from '../format'
import TreeList from '../layout/TreeList.vue'
import { organisationName } from '../session'
import { useShownPages } from '../space/shown-pages'
import type { TreeEntry } from '../space/tree'
import OrganisationLogo from '../ui/OrganisationLogo.vue'

const props = defineProps<{
  /** The shared folder or space. */
  folder: TreeEntry
}>()
const { currentPath, getPageAddress } = useShownPages()

const isSpace = computed(() => props.folder.path === '')
const path = computed(() => props.folder.page ?? props.folder.path)
</script>

<template>
  <aside class="side">
    <div class="top">
      <div class="head">
        <OrganisationLogo :size="36" />
        <strong class="truncate grow">{{ organisationName }}</strong>
      </div>
    </div>
    <nav class="scroll" aria-label="Pages">
      <p class="heading">{{ isSpace ? 'Shared space' : 'Shared folder' }}</p>
      <div class="space">
        <RouterLink :to="getPageAddress(path)" class="side-row" :class="{ selected: currentPath === path }">
          <LibraryBig v-if="isSpace" class="icon coloured" :style="{ color: getNameColour(folder.title) }" />
          <Folder v-else class="icon" />
          <span class="name-lines" :title="folder.title">{{ folder.title }}</span>
        </RouterLink>
      </div>
      <TreeList :entries="folder.children" />
    </nav>
  </aside>
</template>

<style scoped src="../layout/sidebar.css"></style>
