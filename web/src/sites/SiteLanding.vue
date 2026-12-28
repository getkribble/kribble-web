<script setup lang="ts">
import SiteLinks from './SiteLinks.vue'
import SitePicture from './SitePicture.vue'
import { createFolderEntry, type LandingForm, type SiteFolder } from './sites'

const props = defineProps<{
  folders: SiteFolder[]
  /** The defaults for an empty title and text. */
  siteTitle: string
  siteDescription: string
  /** True when the site has its own first page, which the landing page replaces. */
  hasStartPage: boolean
}>()
const landing = defineModel<LandingForm>({ required: true })

function addFirstCards() {
  const { isOn, cards } = landing.value
  if (!isOn || cards.length > 0) return

  const topFolders = props.folders.filter((folder) => !folder.path.includes('/'))
  cards.push(...topFolders.map((folder) => createFolderEntry(folder.path)))
}
</script>

<template>
  <div class="part">
    <h2>Landing page</h2>
    <label class="switch">
      <input v-model="landing.isOn" type="checkbox" @change="addFirstCards" />
      Show a landing page
    </label>
    <p v-if="landing.isOn && hasStartPage" class="quiet">Replaces the start page of the space.</p>
    <p v-else-if="!landing.isOn" class="quiet">
      The site opens with {{ hasStartPage ? 'the start page of the space' : 'the first page' }}.
    </p>

    <div v-if="landing.isOn" class="stack">
      <label class="field">
        Headline <input v-model="landing.title" class="input" :placeholder="siteTitle" />
      </label>
      <label class="field">
        Text
        <textarea v-model="landing.text" class="input" rows="3" :placeholder="siteDescription" />
        <small>Supports Markdown, such as links and **bold**.</small>
      </label>
      <SitePicture v-model="landing.picture" name="picture" />
      <div>
        <h3>Buttons</h3>
        <SiteLinks v-model="landing.buttons" :folders="folders" />
      </div>
      <div>
        <h3>Cards</h3>
        <SiteLinks v-model="landing.cards" :folders="folders" are-cards />
      </div>
    </div>
  </div>
</template>

<style scoped>
.part { border-top: 1px solid var(--line); }
.stack { margin-top: 1rem; }
.switch { display: flex; align-items: center; gap: 0.5rem; margin: 0.6rem 0 0.35rem; }
h3 { margin: 0; font-size: 13px; font-weight: 550; }
textarea { display: block; resize: vertical; }
</style>
