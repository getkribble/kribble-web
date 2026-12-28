<script setup lang="ts">
import { Plus, X } from '@lucide/vue'
import { computed, reactive } from 'vue'
import type { Site, SiteChanges } from '../api'
import { getFolder } from '../paths'
import { me } from '../session'
import { useSpace } from '../space/space'
import { findFolder, type TreeEntry } from '../space/tree'
import { currentTeam } from '../teams/teams-and-spaces'
import Avatar from '../ui/Avatar.vue'
import { showError } from '../ui/messages'
import Select from '../ui/Select.vue'
import SiteLanding from './SiteLanding.vue'
import SiteLinks from './SiteLinks.vue'
import SiteLook from './SiteLook.vue'
import SitePicture from './SitePicture.vue'
import {
  type SiteFolder, toLandingForm, toLandingPage, toLinkEntry, toLookSettings, toNavItem, toSiteLook,
} from './sites'

const props = defineProps<{
  /** Undefined for a new site. */
  site?: Site
  /** The publish targets besides this server. */
  targets: string[]
  /** The available generators, with the default first. */
  generators: string[]
}>()
const emit = defineEmits<{ saved: []; cancel: [] }>()
const space = useSpace()

/** Such as hu or pt-br. */
const LANGUAGE_CODE = /^[a-z]{2}(-[a-z]+)?$/i

const settings = props.site?.settings
const form = reactive({
  slug: props.site?.slug ?? space.slug,
  folder: props.site?.folder ?? '',
  target: props.site?.target ?? '',
  generator: getChosenGenerator(),
  isPublic: props.site?.isPublic ?? false,
  title: settings?.title ?? space.details.value!.name,
  description: settings?.description ?? '',
  look: toSiteLook(settings ?? {}),
  landing: toLandingForm(settings?.landing),
  menu: (settings?.nav ?? []).map(toLinkEntry),
  languages: Object.entries(settings?.languages ?? {}).map(([folder, name]) => ({ folder, name })),
})

const defaultIcon = computed(() => currentTeam.value?.picture ?? me.value?.organisation.picture)

const slugHint = computed(() => {
  if (form.target) return `Name of the site at ${form.target}`
  return `${location.origin}/sites/${form.slug}/`
})

/** Falls back to the default when the server no longer has the chosen one. */
function getChosenGenerator() {
  const chosen = props.site?.generator ?? ''
  return props.generators.includes(chosen) ? chosen : props.generators[0]!
}

// ---- folders ----

const folderChoices = computed(() => [
  { value: '', label: 'The whole space' },
  ...getAllFolders(space.tree.value).map(({ path }) => ({ value: path, label: path })),
])
const targetChoices = computed(() => [{ value: '', label: 'This server' }, ...toChoices(props.targets)])
const VISIBILITY_CHOICES = [
  { value: false, label: 'People with access to this space' },
  { value: true, label: 'Public' },
]

function toChoices(names: string[]) {
  return names.map((name) => ({ value: name, label: name }))
}

/** The paths are relative to the top of the site. */
const siteFolders = computed<SiteFolder[]>(() => {
  const folders = getAllFolders(findFolder(space.tree.value, form.folder)!)
  const prefixLength = form.folder ? form.folder.length + 1 : 0
  return folders.map((folder) => ({ path: folder.path.slice(prefixLength), title: folder.title }))
})
const topFolders = computed(() => siteFolders.value.filter((folder) => isTopFolder(folder.path)))

/** The targets for the menu and the landing page. All languages have the same folders, so the main one is enough. */
const linkFolders = computed(() => siteFolders.value.filter((folder) => !isInLanguageFolder(folder.path)))

/** True when the published folder has its own text, which is the start page. */
const hasStartPage = computed(() => {
  return space.notes.value.some(({ path, hasOnlyTitle }) => {
    return space.isFolderPage(path) && getFolder(path) === form.folder && !hasOnlyTitle
  })
})

/** Includes nested folders. */
function getAllFolders(top: TreeEntry): TreeEntry[] {
  const folders = top.children.filter((entry) => entry.isFolder)
  return folders.flatMap((folder) => [folder, ...getAllFolders(folder)])
}

function isTopFolder(path: string) {
  return !path.includes('/')
}

function isInLanguageFolder(path: string) {
  const topFolder = path.split('/')[0]
  return form.languages.some((language) => language.folder !== '' && language.folder === topFolder)
}

// ---- languages ----

function addLanguage() {
  if (form.languages.length === 0) form.languages.push({ folder: '', name: 'English' })

  // Only suggests a folder that is named like a language code. Otherwise the user chooses.
  const folder = topFolders.value.find(({ path }) => LANGUAGE_CODE.test(path) && !isInLanguageFolder(path))
  form.languages.push({ folder: folder?.path ?? '', name: '' })
}

function removeLanguage(index: number) {
  form.languages.splice(index, 1)
  if (form.languages.length === 1) form.languages = []
}

// ---- saving ----

async function submit() {
  const [, ...translations] = form.languages
  if (translations.some((language) => language.folder === '')) {
    showError('Choose a folder for each language.')
    return
  }

  const changes: SiteChanges = {
    generator: form.generator,
    // Sites on other servers are always public.
    isPublic: form.target !== '' || form.isPublic,
    settings: {
      title: form.title,
      description: form.description,
      ...toLookSettings(form.look),
      landing: toLandingPage(form.landing),
      nav: form.menu.map(toNavItem),
      languages: Object.fromEntries(form.languages.map(({ folder, name }) => [folder, name])),
    },
  }

  if (props.site) {
    await space.api.updateSite(props.site.id, changes)
  } else {
    const { slug, folder, target } = form
    await space.api.addSite({ slug, folder, target, ...changes })
  }
  emit('saved')
}
</script>

<template>
  <form class="sheet" @submit.prevent="submit">
    <div class="stack">
      <h2>{{ site ? site.settings.title : 'Publish a site' }}</h2>
      <label class="field">Title <input v-model="form.title" class="input" required maxlength="100" /></label>
      <div class="field">
        Icon
        <SitePicture v-model="form.look.logo" name="icon" is-icon class="icon-choice">
          <Avatar v-if="defaultIcon" :name="form.title" :picture="defaultIcon" :size="40" />
        </SitePicture>
        <small>Shown next to the title and in the browser tab. Default: the picture of the team or organisation.</small>
      </div>
      <label class="field">Description <input v-model="form.description" class="input" /></label>
      <template v-if="!site">
        <label class="field">
          What to publish
          <Select v-model="form.folder" :choices="folderChoices" />
        </label>
        <label v-if="targets.length > 0" class="field">
          Target
          <Select v-model="form.target" :choices="targetChoices" />
        </label>
        <label class="field">
          Address
          <input
            v-model="form.slug"
            class="input"
            required
            pattern="[a-z0-9]+(-[a-z0-9]+)*"
            title="Lowercase letters, numbers and dashes"
          />
          <small>{{ slugHint }}</small>
        </label>
      </template>
      <p v-if="form.target" class="quiet">Sites at {{ form.target }} are public.</p>
      <label v-else class="field">
        Visibility
        <Select v-model="form.isPublic" :choices="VISIBILITY_CHOICES" />
      </label>
      <label v-if="generators.length > 1" class="field">
        Generator
        <Select v-model="form.generator" :choices="toChoices(generators)" />
        <small>Determines the layout, navigation and search of the site.</small>
      </label>
    </div>

    <SiteLook v-model="form.look" />

    <SiteLanding
      v-model="form.landing"
      :folders="linkFolders"
      :site-title="form.title"
      :site-description="form.description"
      :has-start-page="hasStartPage"
    />

    <div class="part">
      <h2>Top navigation</h2>
      <p class="quiet">
        Each folder becomes a section with its own sidebar. All other pages stay in the main sidebar.
      </p>
      <SiteLinks v-model="form.menu" :folders="linkFolders" />
    </div>

    <div class="part">
      <h2>Languages</h2>
      <p class="quiet">Each translation needs its own folder with the same pages.</p>
      <ul v-if="form.languages.length > 0" class="items">
        <li v-for="(language, i) in form.languages" :key="i">
          <span v-if="i === 0 && !language.folder" class="main-language">Everything else</span>
          <Select
            v-else
            v-model="language.folder"
            :choices="toChoices(topFolders.map((folder) => folder.path))"
            name="Folder of the language"
            placeholder="Choose its folder"
          />
          <input v-model="language.name" class="input" aria-label="Language" required placeholder="Magyar" />
          <button type="button" class="bare square" title="Remove the language" @click="removeLanguage(i)">
            <X class="icon small" />
          </button>
        </li>
      </ul>
      <p class="add-buttons">
        <button type="button" class="bare" :disabled="topFolders.length === 0" @click="addLanguage">
          <Plus class="icon small" />Language
        </button>
      </p>
    </div>

    <footer>
      <span />
      <span class="actions">
        <button type="button" class="button" @click="emit('cancel')">Cancel</button>
        <button class="button primary">{{ site ? 'Save and publish' : 'Publish' }}</button>
      </span>
    </footer>
  </form>
</template>

<style scoped src="./site-form.css"></style>
<style scoped>
.part { border-top: 1px solid var(--line); }
.icon-choice { margin-top: 0.375rem; }
.main-language { flex: 1; font-size: 13px; color: var(--text-soft); }
</style>
