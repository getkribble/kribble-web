<script setup lang="ts">
import { X } from '@lucide/vue'
import { nextTick, ref, useTemplateRef, watch } from 'vue'
import { createSpaceApi, type ShareLink } from '../api'
import { getErrorMessage } from '../errors'
import { formatDateTime } from '../format'
import { copyText } from '../page-ui'
import { isInFolder } from '../paths'
import Select from '../ui/Select.vue'
import { shareRequest } from './open-share-dialog'

const COPIED_DURATION_MS = 1500

const NEVER = 'never'
/** The values are hours. */
const EXPIRY_CHOICES = [
  { value: '1', label: 'After 1 hour' },
  { value: '24', label: 'After 1 day' },
  { value: '168', label: 'After 7 days' },
  { value: '720', label: 'After 30 days' },
  { value: NEVER, label: 'Never' },
]

const dialog = useTemplateRef<HTMLDialogElement>('dialog')
const expiry = ref('720')
const links = ref<ShareLink[]>([])
const copiedId = ref('')
/** In the dialog, because messages are behind it. */
const errorMessage = ref('')

watch(shareRequest, async (request) => {
  if (!request) {
    dialog.value?.close()
    return
  }

  links.value = []
  await nextTick()
  dialog.value?.showModal()
  await tryTo(loadLinks)
})

async function tryTo(action: () => Promise<void>) {
  errorMessage.value = ''
  try {
    await action()
  } catch (error) {
    errorMessage.value = getErrorMessage(error)
  }
}

/** Also shows the links of folders around the page or folder, because they share it too, and those inside of it. */
async function loadLinks() {
  const { space, path } = shareRequest.value!
  const allLinks = await createSpaceApi(space).getShareLinks()
  if (shareRequest.value?.space !== space || shareRequest.value.path !== path) return // closed meanwhile
  links.value = allLinks.filter((link) => isInFolder(link.path, path) || isInFolder(path, link.path))
}

async function addLink() {
  const { space, path } = shareRequest.value!
  const hours = expiry.value === NEVER ? undefined : Number(expiry.value)
  const link = await createSpaceApi(space).addShareLink(path, hours)
  await loadLinks()
  await copyLink(link)
}

async function deleteLink(link: ShareLink) {
  await createSpaceApi(shareRequest.value!.space).deleteShareLink(link.id)
  await loadLinks()
}

async function copyLink(link: ShareLink) {
  await copyText(getAddress(link))
  copiedId.value = link.id
  setTimeout(() => (copiedId.value = ''), COPIED_DURATION_MS)
}

function getAddress(link: ShareLink) {
  return `${location.origin}/shared/${link.secret}`
}

function describeLink(link: ShareLink) {
  if (!link.isWorking) return `Doesn’t work, because ${link.author} can no longer edit this space`
  const expiryText = link.expiresAt ? `Expires ${formatDateTime(link.expiresAt)}` : 'Never expires'
  return `${expiryText} · created by ${link.author}`
}

function getSharedName(link: ShareLink) {
  if (link.path === shareRequest.value!.path) return `This ${shareRequest.value!.kind}`
  return link.path || 'The whole space'
}

function close() {
  shareRequest.value = null
}
</script>

<template>
  <dialog ref="dialog" class="floating dialog" aria-labelledby="share-title" @cancel.prevent="close">
    <div v-if="shareRequest" class="stack">
      <header class="row">
        <h2 id="share-title" class="grow">Share {{ shareRequest.title }}</h2>
        <button type="button" class="bare square" aria-label="Close" @click="close"><X class="icon" /></button>
      </header>
      <p class="quiet">
        Anyone with the link can read
        {{ shareRequest.kind === 'page' ? 'this page' : `this ${shareRequest.kind} and all of its pages` }}
        without an account.
      </p>
      <form class="new" @submit.prevent="tryTo(addLink)">
        <label class="field grow">Link expires<Select v-model="expiry" :choices="EXPIRY_CHOICES" /></label>
        <button class="button primary">Create link</button>
      </form>
      <p v-if="errorMessage" class="error" role="alert">{{ errorMessage }}</p>
      <ul v-if="links.length > 0" class="rows">
        <li v-for="link in links" :key="link.id" class="row">
          <span class="grow">
            <strong class="name-lines">{{ getSharedName(link) }}</strong>
            <span class="meta">{{ describeLink(link) }}</span>
          </span>
          <button class="bare" @click="tryTo(() => copyLink(link))">{{ link.id === copiedId ? 'Copied' : 'Copy' }}</button>
          <button class="bare danger remove" @click="tryTo(() => deleteLink(link))">Remove</button>
        </li>
      </ul>
    </div>
  </dialog>
</template>

<style scoped>
header { margin: -0.4rem -0.5rem -0.25rem 0; }
h2 { overflow-wrap: anywhere; }
.new { display: flex; align-items: end; gap: 0.6rem; }
.new .button { min-height: 2.3125rem; } /* as high as the selection */
.error { font-size: 13px; color: var(--danger); }
.rows .row { gap: 0.25rem; padding: 0.65rem 0; }
.rows .remove { margin-left: 0; }
</style>
