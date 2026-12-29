<script setup lang="ts">
import { FileText, Folder, Search, X } from '@lucide/vue'
import { computed, nextTick, onBeforeUnmount, onMounted, ref, shallowRef, useTemplateRef, watch } from 'vue'
import { useRoute } from 'vue-router'
import { api, createSpaceApi, isBranchSpace, type Note, type SearchResult } from '../api'
import { renderHtml } from '../engine'
import { vPageHtml } from '../page/page-html'
import { getPageAddress, getPageLocation, isInFolder } from '../paths'
import { router } from '../router'
import { currentTeam, getSpaceName, spaces } from '../teams/teams-and-spaces'
import { showError } from '../ui/messages'
import { isSearchOpen, openSearch } from './open-search'
import { findFolders, findSpaces, findTypedSpace, getFolders, getPlaceName, splitQuery, type Place } from './places'
import { recentPages } from './recent-pages'

const SEARCH_DELAY_MS = 120

const dialog = useTemplateRef<HTMLDialogElement>('dialog')
const input = useTemplateRef<HTMLInputElement>('input')
const list = useTemplateRef<HTMLElement>('list')
const route = useRoute()

// ---- opening and closing ----

watch(isSearchOpen, (isOpen) => {
  if (isOpen) {
    dialog.value?.showModal()
    startOver()
  } else {
    dialog.value?.close()
  }
})

function startOver() {
  selectedIndex.value = 0
  input.value?.select()
}

function onKeydown(event: KeyboardEvent) {
  const isShortcut = (event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'k'
  if (!isShortcut) return
  event.preventDefault()
  if (isSearchOpen.value) startOver()
  else openSearch()
}
onMounted(() => addEventListener('keydown', onKeydown))
onBeforeUnmount(() => removeEventListener('keydown', onKeydown))

const query = ref('')
const selectedIndex = ref(0)

// ---- the place to search in ----

const place = ref<Place | null>(null)
watch(currentTeam, (team, oldTeam) => {
  if (team?.slug !== oldTeam?.slug) place.value = null
})

/** What is entered after "in:", or null. */
const typedPlace = computed(() => splitQuery(query.value)?.place ?? null)
const typedSpace = computed(() => findTypedSpace(typedPlace.value ?? '', spaces.value))
/** The folders of the typed space. Null until they have loaded. */
const folders = shallowRef<string[] | null>(null)

watch(typedSpace, async (space) => {
  folders.value = null
  if (!space) return
  try {
    const pages = await createSpaceApi(space.slug).getNotes()
    if (space === typedSpace.value) folders.value = getFolders(pages)
  } catch (error) {
    showError(error)
  }
})

const matchingPlaces = computed(() => {
  if (typedPlace.value === null) return []
  if (typedSpace.value) return findFolders(typedPlace.value, typedSpace.value, folders.value ?? [])
  return findSpaces(typedPlace.value, spaces.value)
})

function choosePlace(newPlace: Place | undefined) {
  if (!newPlace) return
  query.value = splitQuery(query.value)?.words ?? ''
  place.value = newPlace
  input.value?.focus()
}

function removePlace() {
  place.value = null
  input.value?.focus()
}

/** Tab continues with the folders of a space. */
function onTab(event: KeyboardEvent) {
  const selectedPlace = matchingPlaces.value[selectedIndex.value]
  if (!selectedPlace) return
  event.preventDefault()
  if (selectedPlace.folder) {
    choosePlace(selectedPlace)
  } else {
    const words = splitQuery(query.value)?.words
    query.value = `${words ? `${words} ` : ''}in:${selectedPlace.spaceName}/`
  }
}

function onBackspace() {
  if (query.value === '') place.value = null
}

// ---- results ----

const hasQuery = computed(() => query.value.trim() !== '')
const results = ref<SearchResult[]>([])
/** The text that the results are for. It differs from the input until the answer arrives. */
const searchedText = ref('')

/** The recent pages before anything is typed. */
const visibleResults = computed<SearchResult[]>(() => {
  if (hasQuery.value) return results.value
  const pagesInPlace = recentPages.value.filter((page) => {
    if (place.value) return page.space === place.value.space && isInFolder(page.path, place.value.folder)
    return spaces.value.some(({ slug }) => slug === page.space)
  })
  return pagesInPlace.map((page) => ({ ...page, spaceName: getSpaceName(page.space), branch: null, snippet: '' }))
})

let searchTimer: ReturnType<typeof setTimeout> | undefined
watch([query, place], () => {
  clearTimeout(searchTimer)
  selectedIndex.value = 0
  if (typedPlace.value !== null) return
  if (hasQuery.value) searchTimer = setTimeout(() => void search(), SEARCH_DELAY_MS)
  else results.value = []
})

async function search() {
  const searchedQuery = query.value
  const searchedPlace = place.value
  const openSpace = String(route.params.space ?? '')
  const branchSpace = isBranchSpace(openSpace) ? openSpace : null
  try {
    const found = await api.search(searchedQuery, currentTeam.value?.slug ?? '', searchedPlace, branchSpace)
    const isOutdated = searchedQuery !== query.value || searchedPlace !== place.value
    if (isOutdated) return
    results.value = sortOpenSpaceFirst(found)
    searchedText.value = searchedQuery
    selectedIndex.value = 0
  } catch (error) {
    showError(error)
  }
}

function sortOpenSpaceFirst(found: SearchResult[]) {
  const openSpace = route.params.space
  return [
    ...found.filter((result) => result.space === openSpace),
    ...found.filter((result) => result.space !== openSpace),
  ]
}

async function moveSelection(step: 1 | -1) {
  const count = typedPlace.value === null ? visibleResults.value.length : matchingPlaces.value.length
  if (count === 0) return
  selectedIndex.value = (selectedIndex.value + step + count) % count
  await nextTick()
  list.value?.querySelector('.selected')?.scrollIntoView({ block: 'nearest' })
}

function onEnter() {
  if (typedPlace.value === null) openResult(selectedResult.value)
  else choosePlace(matchingPlaces.value[selectedIndex.value])
}

function openResult(result: SearchResult | undefined) {
  if (!result) return
  isSearchOpen.value = false
  void router.push(getPageAddress(result.space, result.path))
}

/** "Docs › guides", or "Docs › next › guides" on the git branch next. */
function getPlace(result: SearchResult) {
  const folders = result.path.split('/').slice(0, -1)
  const branch = result.branch ? [result.branch] : []
  return [result.spaceName, ...branch, ...folders].join(' › ')
}

/** Every second part is a match. */
function splitSnippet(snippet: string) {
  return snippet.split(/[\u0001\u0002]/)
}

// ---- the text of the selected page ----

const preview = shallowRef<{ title: string; html: string } | null>(null)
const selectedResult = computed(() => {
  return typedPlace.value === null ? visibleResults.value[selectedIndex.value] : undefined
})

watch([selectedResult, isSearchOpen], async ([result, isOpen]) => {
  if (!result || !isOpen) {
    preview.value = null
    return
  }

  const note = await getNoteIfPossible(result)
  const isOutdated = result !== selectedResult.value
  if (isOutdated) return

  if (note?.text) {
    const html = renderHtml(note.text, getPageLocation(result.space, result.path))
    preview.value = { title: note.title, html }
  } else {
    preview.value = null
  }
})

async function getNoteIfPossible(result: SearchResult): Promise<Note | null> {
  try {
    return await createSpaceApi(result.space).getNote(result.path)
  } catch {
    return null // such as a deleted recent page
  }
}
</script>

<template>
  <dialog
    ref="dialog"
    class="floating search"
    aria-label="Search"
    @close="isSearchOpen = false"
    @click.self="isSearchOpen = false"
  >
    <div class="query">
      <Search class="icon" />
      <button v-if="place" type="button" class="chosen-place" :aria-label="`Remove ${getPlaceName(place)}`" @click="removePlace">
        <span class="truncate">{{ getPlaceName(place) }}</span>
        <X class="icon" />
      </button>
      <input
        ref="input"
        v-model="query"
        type="search"
        :placeholder="place ? 'Search titles and text' : 'Search, or enter in: to choose a space or folder'"
        aria-label="Search"
        @keydown.down.prevent="moveSelection(1)"
        @keydown.up.prevent="moveSelection(-1)"
        @keydown.enter.prevent="onEnter"
        @keydown.tab.exact="onTab"
        @keydown.backspace="onBackspace"
      />
      <kbd>ESC</kbd>
    </div>
    <div class="columns">
      <div v-if="typedPlace !== null" ref="list" class="results">
        <p v-if="matchingPlaces.length > 0" class="meta list-title">{{ typedSpace ? 'Folders' : 'Spaces' }}</p>
        <ul>
          <li v-for="(match, index) in matchingPlaces" :key="`${match.space}/${match.folder}`">
            <a
              href="#"
              :class="{ selected: index === selectedIndex }"
              @mousemove="selectedIndex = index"
              @click.prevent="choosePlace(match)"
            >
              <span class="tile">
                <Folder class="icon" />
              </span>
              <span class="grow place-name truncate">{{ getPlaceName(match) }}</span>
            </a>
          </li>
        </ul>
        <p v-if="matchingPlaces.length === 0 && (!typedSpace || folders)" class="empty quiet">
          No {{ typedSpace ? 'folders' : 'spaces' }} match “{{ typedPlace }}”.
        </p>
      </div>
      <div v-else ref="list" class="results">
        <p v-if="!hasQuery && visibleResults.length > 0" class="meta list-title">Recent</p>
        <ul>
          <li v-for="(result, index) in visibleResults" :key="result.space + result.path">
            <a
              href="#"
              :class="{ selected: index === selectedIndex }"
              @mousemove="selectedIndex = index"
              @click.prevent="openResult(result)"
            >
              <span class="tile">
                <FileText class="icon" />
              </span>
              <span class="grow">
                <span class="meta truncate place">{{ getPlace(result) }}</span>
                <strong class="truncate">{{ result.title }}</strong>
                <span v-if="result.snippet" class="snippet">
                  <template v-for="(part, i) in splitSnippet(result.snippet)" :key="i">
                    <mark v-if="i % 2 === 1">{{ part }}</mark><template v-else>{{ part }}</template>
                  </template>
                </span>
              </span>
            </a>
          </li>
        </ul>
        <p v-if="hasQuery && results.length === 0 && searchedText === query" class="empty quiet">
          No pages match “{{ query.trim() }}”.
        </p>
        <p v-else-if="!hasQuery && visibleResults.length === 0" class="empty quiet">Enter a search term.</p>
      </div>
      <div v-if="preview" class="preview">
        <h2 class="title">{{ preview.title }}</h2>
        <div class="page" inert v-page-html="preview.html" />
      </div>
    </div>
    <footer class="meta">
      <span><kbd>↑</kbd> <kbd>↓</kbd> move</span>
      <span><kbd>↵</kbd> {{ typedPlace === null ? 'open' : 'choose' }}</span>
      <span v-if="matchingPlaces.length > 0 && !typedSpace"><kbd>tab</kbd> show folders</span>
      <span class="grow" />
      <span><kbd>esc</kbd> close</span>
    </footer>
  </dialog>
</template>

<style scoped>
.search {
  width: min(56rem, calc(100vw - 1.5rem));
  max-height: none;
  margin: 12vh auto auto;
  padding: 0;
  border-radius: 1rem;
  overflow: hidden;
}

.search::backdrop { background: rgb(28 25 23 / 0.24); backdrop-filter: blur(3px); }

.query {
  display: flex;
  align-items: center;
  gap: 0.75rem;
  padding: 0 1rem;
  border-bottom: 1px solid var(--line);
}

.query .icon { color: var(--text-quiet); }

.query input {
  flex: 1;
  min-width: 0;
  height: 3.25rem;
  border: 0;
  background: none;
  font-size: 15px;
  outline: none;
}

.query input::-webkit-search-cancel-button { display: none; }

.chosen-place {
  display: flex;
  align-items: center;
  gap: 0.375rem;
  min-width: 0;
  max-width: 50%;
  padding: 0.25rem 0.5rem;
  border-radius: 0.375rem;
  background: var(--chosen);
  font-size: 13px;
}

.chosen-place .icon { flex: none; width: 0.875rem; height: 0.875rem; }
.columns { display: flex; height: min(26rem, 60vh); }

.results {
  flex: 1;
  min-width: 0;
  overflow-y: auto;
  padding: 0.375rem;
}

.list-title { padding: 0.375rem 0.75rem 0.25rem; }

.results a {
  display: flex;
  gap: 0.75rem;
  padding: 0.625rem 0.75rem;
  border-radius: 0.5rem;
}

.results a.selected { background: var(--chosen); }
.results a.selected .tile { color: var(--accent-text); }

.tile {
  display: grid;
  flex: none;
  place-items: center;
  width: 2rem;
  height: 2rem;
  margin-top: 0.125rem;
  border-radius: 0.5rem;
  background: var(--hover);
  color: var(--text-quiet);
}

.place { display: block; }
.place-name { align-self: center; }
strong { display: block; font-weight: 500; }

.snippet {
  display: -webkit-box;
  margin-top: 0.25rem;
  overflow: hidden;
  font-size: 12px;
  line-height: 1.6;
  color: var(--text-soft);
  -webkit-line-clamp: 2;
  -webkit-box-orient: vertical;
}

mark {
  padding: 0 0.1rem;
  border-radius: 0.125rem;
  background: color-mix(in srgb, var(--accent) 17%, transparent);
  font-weight: 500;
  color: inherit;
}

.empty { padding: 2.5rem 1rem; text-align: center; }

.preview {
  flex: 1.15;
  min-width: 0;
  overflow-y: auto;
  padding: 1.25rem 1.5rem;
  border-left: 1px solid var(--line);
}

.preview .title { margin-bottom: 1rem; font-size: 1.35rem; }
.preview .page { font-size: 13.5px; }
.preview .page :deep(> h1:first-child) { display: none; }

footer {
  display: flex;
  gap: 1rem;
  padding: 0.5rem 1rem;
  border-top: 1px solid var(--line);
}

@media (max-width: 820px) {
  .preview, footer { display: none; }
  .search { margin-top: 0.75rem; }
}
</style>
