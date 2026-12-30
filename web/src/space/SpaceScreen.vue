<script setup lang="ts">
// The settings of a space fill the window. Its other screens are in the AppLayout.
import { computed, onBeforeUnmount, onMounted, provide } from 'vue'
import { useRoute } from 'vue-router'
import { isPlainShortcut } from '../browser'
import AppLayout, { type Crumb } from '../layout/AppLayout.vue'
import { addPage } from '../page/page-actions'
import { getFolder } from '../paths'
import SitesDialog from '../sites/SitesDialog.vue'
import { shownPagesKey } from './shown-pages'
import { createSpaceState, spaceKey } from './space'
import { doWaitingAction } from './space-menu'
import { getFolderChain } from './tree'

const props = defineProps<{
  /** The slug, from the address. */
  space: string
}>()
const route = useRoute()

const space = createSpaceState(props.space)
provide(spaceKey, space)
provide(shownPagesKey, space)

onMounted(async () => {
  await space.load()
  await doWaitingAction(space)
})

/** N creates a page next to the open one. */
function onKeydown(event: KeyboardEvent) {
  if (event.key !== 'n' || !isPlainShortcut(event)) return
  const path = space.currentPath.value
  if (route.meta.isFullWindow || !space.canWriteTo(path)) return

  event.preventDefault()
  addPage(space, path.endsWith('.md') ? getFolder(path) : path)
}
onMounted(() => addEventListener('keydown', onKeydown))
onBeforeUnmount(() => removeEventListener('keydown', onKeydown))

const crumbs = computed<Crumb[]>(() => {
  const spaceCrumbs = getSpaceCrumbs()
  if (route.meta.title) return [...spaceCrumbs, { text: route.meta.title }]

  const path = space.currentPath.value
  const folders = getFolderChain(space.tree.value, path)
  const folderCrumbs = folders.map((folder) => ({
    text: folder.title,
    address: space.getPageAddress(folder.page ?? folder.path),
  }))
  const crumbsToFolder = [...spaceCrumbs, ...folderCrumbs]

  const page = space.pages.value.find((other) => other.path === path)
  // The page of a folder is already included, as the folder.
  const isFolderPage = crumbsToFolder.at(-1)!.address === space.getPageAddress(path)
  return page && !isFolderPage ? [...crumbsToFolder, { text: page.title }] : crumbsToFolder
})

function getSpaceCrumbs(): Crumb[] {
  const spaceCrumb = { text: space.details.value?.name ?? '', address: `/s/${space.mainSlug.value}/` }
  if (!space.details.value?.parent) return [spaceCrumb]
  const branchName = space.git.openBranches.value[0]?.branch.name ?? ''
  return [spaceCrumb, { text: branchName, address: `/s/${space.slug}/` }]
}
</script>

<template>
  <div v-if="space.errorMessage.value" class="not-found">
    <h1 class="title">There is nothing here</h1>
    <p class="subtitle">{{ space.errorMessage.value }}</p>
    <RouterLink to="/" class="button">Your spaces</RouterLink>
  </div>
  <RouterView v-else-if="route.meta.isFullWindow && space.details.value" />
  <AppLayout v-else-if="!route.meta.isFullWindow" :crumbs="crumbs">
    <RouterView v-if="space.details.value" />
  </AppLayout>
  <SitesDialog />
</template>

<style scoped>
.not-found { max-width: 34rem; margin: 20vh auto; padding: 0 1.5rem; }
.not-found .subtitle { margin: 0.75rem 0 1.5rem; }
</style>
