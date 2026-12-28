<script setup lang="ts">
import { ArrowDown, ArrowUp, Folder, Link, Plus, X } from '@lucide/vue'
import { computed } from 'vue'
import Select from '../ui/Select.vue'
import SitePicture from './SitePicture.vue'
import { createFolderEntry, createLinkEntry, type LinkEntry, type SiteFolder } from './sites'

const props = defineProps<{
  folders: SiteFolder[]
  /** Cards also have a description and a picture. */
  areCards?: boolean
}>()
const entries = defineModel<LinkEntry[]>({ required: true })

const folderChoices = computed(() => props.folders.map(({ path }) => ({ value: path, label: path })))
const newTopFolders = computed(() =>
  props.folders.filter(({ path }) => !path.includes('/') && !entries.value.some((entry) => entry.folder === path)))

/** Adds a folder that isn't in the list yet. The user can change it. */
function addFolder() {
  const folder = newTopFolders.value[0] ?? props.folders[0]!
  entries.value.push(createFolderEntry(folder.path))
}

function addEveryFolder() {
  entries.value.push(...newTopFolders.value.map((folder) => createFolderEntry(folder.path)))
}

function moveEntry(from: number, to: number) {
  const [entry] = entries.value.splice(from, 1)
  entries.value.splice(to, 0, entry!)
}

function findFolder(path: string) {
  return props.folders.find((folder) => folder.path === path)
}
</script>

<template>
  <ul v-if="entries.length > 0" class="items">
    <li v-for="(entry, i) in entries" :key="i">
      <template v-if="entry.isFolder">
        <Folder class="icon" />
        <Select v-model="entry.folder" :choices="folderChoices" name="Folder" :placeholder="`${entry.folder} (missing)`" />
        <input
          v-model="entry.text"
          class="input"
          aria-label="Name"
          :placeholder="findFolder(entry.folder)?.title ?? entry.folder"
        />
      </template>
      <template v-else>
        <Link class="icon" />
        <input
          v-model="entry.link"
          class="input"
          aria-label="Link address"
          required
          placeholder="https://discord.gg/…"
        />
        <input v-model="entry.text" class="input" aria-label="Name" required placeholder="Discord" />
      </template>
      <span class="entry-buttons">
        <button type="button" class="bare square" title="Move up" :disabled="i === 0" @click="moveEntry(i, i - 1)">
          <ArrowUp class="icon small" />
        </button>
        <button
          type="button"
          class="bare square"
          title="Move down"
          :disabled="i === entries.length - 1"
          @click="moveEntry(i, i + 1)"
        >
          <ArrowDown class="icon small" />
        </button>
        <button type="button" class="bare square" title="Remove" @click="entries.splice(i, 1)">
          <X class="icon small" />
        </button>
      </span>
      <div v-if="areCards" class="card-details">
        <input
          v-model="entry.description"
          class="input"
          aria-label="Description"
          :placeholder="entry.isFolder ? 'Description (default: the folder’s)' : 'Description'"
        />
        <SitePicture v-model="entry.picture" name="picture" />
      </div>
    </li>
  </ul>
  <p class="add-buttons">
    <button type="button" class="bare" :disabled="folders.length === 0" @click="addFolder">
      <Plus class="icon small" />Folder
    </button>
    <button type="button" class="bare" @click="entries.push(createLinkEntry())"><Plus class="icon small" />Link</button>
    <button v-if="newTopFolders.length > 1" type="button" class="bare" @click="addEveryFolder">
      <Plus class="icon small" />Every folder
    </button>
  </p>
</template>

<style scoped src="./site-form.css"></style>
<style scoped>
.entry-buttons { display: flex; gap: 0.1rem; }
.card-details { display: flex; flex-wrap: wrap; align-items: center; gap: 0.5rem; width: 100%; margin-bottom: 0.6rem; }
</style>
