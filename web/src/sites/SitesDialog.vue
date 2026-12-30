<script setup lang="ts">
import { X } from '@lucide/vue'
import { nextTick, ref, useTemplateRef, watch } from 'vue'
import type { Site } from '../api'
import { getErrorMessage } from '../errors'
import { router } from '../router'
import { useSpace } from '../space/space'
import { isBuilding } from './sites'
import SiteStatus from './SiteStatus.vue'

const space = useSpace()
const { sites, isDialogOpen, canPublish } = space.sites

const dialog = useTemplateRef<HTMLDialogElement>('dialog')
/** In the dialog, because messages are behind it. */
const errorMessage = ref('')

watch(isDialogOpen, async (isOpen) => {
  if (!isOpen) {
    dialog.value?.close()
    return
  }

  errorMessage.value = ''
  await nextTick()
  dialog.value?.showModal()
  await tryTo(space.sites.load)
})

async function tryTo(action: () => Promise<void>) {
  errorMessage.value = ''
  try {
    await action()
  } catch (error) {
    errorMessage.value = getErrorMessage(error)
  }
}

function needsPublishing(site: Site) {
  return !isBuilding(site) && (site.unpublishedChanges > 0 || site.status === 'failed')
}

async function openSettings() {
  close()
  await router.push(`/s/${space.slug}/-/settings#sites`)
}

function close() {
  isDialogOpen.value = false
}
</script>

<template>
  <dialog ref="dialog" class="floating dialog" aria-labelledby="sites-title" @cancel.prevent="close">
    <div v-if="isDialogOpen" class="stack">
      <header class="row">
        <h2 id="sites-title" class="grow">Sites</h2>
        <button type="button" class="bare square" aria-label="Close" @click="close"><X class="icon" /></button>
      </header>
      <p v-if="errorMessage" class="error" role="alert">{{ errorMessage }}</p>
      <p v-if="canPublish === false" class="quiet">Publishing isn’t set up on this server.</p>
      <p v-else-if="canPublish && sites.length === 0" class="quiet">No sites yet.</p>
      <ul v-else class="rows">
        <li v-for="site in sites" :key="site.id" class="row">
          <SiteStatus :site="site" />
          <button
            v-if="space.isOwner.value && needsPublishing(site)"
            class="button"
            @click="tryTo(() => space.sites.publish(site))"
          >
            {{ site.build > 0 ? 'Publish again' : 'Publish' }}
          </button>
        </li>
      </ul>
      <footer v-if="canPublish && space.isOwner.value" class="row end">
        <button type="button" class="bare" @click="openSettings">Site settings</button>
      </footer>
    </div>
  </dialog>
</template>

<style scoped>
header { margin: -0.4rem -0.5rem -0.25rem 0; }
.error { font-size: 13px; color: var(--danger); }
.rows .row { padding: 0.75rem 0; }
</style>
