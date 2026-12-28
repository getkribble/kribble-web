<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, onMounted, ref, shallowRef, useTemplateRef, watch } from 'vue'
import { useRoute } from 'vue-router'
import type { Note } from '../api'
import Editor from '../editor/Editor.vue'
import { getPageInfo, type PageHeading, renderPage } from '../engine'
import { editOnNewBranch } from '../git/git-actions'
import { useGitConflict } from '../git/git-conflict'
import { router } from '../router'
import RecentChanges from '../space/RecentChanges.vue'
import { useSpace } from '../space/space'
import { findPageEntry } from '../space/tree'
import { showError, showMessage } from '../ui/messages'
import { openConfirmation } from '../ui/open-dialog'
import { openMenu } from '../ui/open-menu'
import { useSettledText } from '../ui/typing-pause'
import CommentList from './CommentList.vue'
import ConflictView from './ConflictView.vue'
import FolderContents from './FolderContents.vue'
import HistoryPanel from './HistoryPanel.vue'
import Outline from './Outline.vue'
import { confirmDiscardNewPage, discardNewPage } from './page-actions'
import { usePageDraft } from './page-draft'
import { getPageMenu } from './page-menu'
import { findClickedPlace, findPlaceBelow, getLineAt, type PagePlace, scrollToPlace } from './page-place'
import PageInfoLine from './PageInfoLine.vue'
import PageProblems from './PageProblems.vue'
import PageToolbar from './PageToolbar.vue'
import RenderedPage from './RenderedPage.vue'
import SaveBar from './SaveBar.vue'
import { deleteUnsavedDraft, getEnginePath, getUnsavedDraft, isNewPage } from './unsaved-drafts'

const props = defineProps<{ note: Note }>()
const emit = defineEmits<{
  /** The open page has a new path, and stays open. */
  pathChange: [path: string]
  /** The editor was closed, and the page is as last saved. */
  cancel: []
}>()

const space = useSpace()
const route = useRoute()

const { draft, path, isRestored, isUntouched, save } = usePageDraft(space, props.note, (newPath) => emit('pathChange', newPath))

/** Undefined for a page that isn't on the server yet, or was deleted. */
const entry = computed(() => findPageEntry(space.tree.value, path.value))
/** Set when this is the page of a folder. */
const folder = computed(() => (entry.value?.isFolder ? entry.value : null))
const isOnServer = computed(() => entry.value !== undefined && !isNewPage(path.value))

const canEdit = computed(() => space.canWriteTo(path.value))
const canEditOnBranch = computed(() => space.canWrite.value && !canEdit.value)
// Unsaved changes from an earlier visit open the editor.
const isEditing = ref(isRestored && canEdit.value)
const hasChanges = computed(() => draft.state !== 'saved' && !isUntouched())

const pageLocation = computed(() => space.getPageLocation(getEnginePath(path.value)))
const renderedPage = computed(() => (isEditing.value ? null : renderPage(draft.text, pageLocation.value)))
/** For the parts around the editor, which would make typing slow in a long page. */
const settledText = useSettledText(() => draft.text)
const pageInfo = computed(() => renderedPage.value?.info ?? getPageInfo(settledText.value, pageLocation.value.path))

// ---- editing ----

const column = useTemplateRef<HTMLElement>('column')
const editor = useTemplateRef<InstanceType<typeof Editor>>('editor')
const pageBody = useTemplateRef<InstanceType<typeof RenderedPage>>('pageBody')
/** The page's position when the editor opened. */
const place = shallowRef<PagePlace | null>(null)
const isPlaceClicked = ref(false)

/** The editor keeps the position of the page on the screen, and gets the cursor there. */
function startEditing() {
  const page = getRenderedPage()
  openEditor(page && findPlaceBelow(page, getBarBottom()), false)
}

function startEditingAt(event: MouseEvent) {
  openEditor(findClickedPlace(event), true)
}

function openEditor(newPlace: PagePlace | null, isClicked: boolean) {
  if (!canEdit.value) return
  place.value = newPlace
  isPlaceClicked.value = isClicked
  isEditing.value = true
}

async function closeEditor() {
  const lastPlace = editor.value?.getPlaceBelow(getBarBottom())
  isEditing.value = false
  await nextTick()
  const page = getRenderedPage()
  if (page && lastPlace) scrollToPlace(page, lastPlace)
}

function getRenderedPage() {
  return column.value?.querySelector(':scope > .page') ?? null
}

/** The sticky bar covers the content below it. */
function getBarBottom() {
  return document.querySelector('.bar')?.getBoundingClientRect().bottom ?? 0
}

/** Keeps the editor open after an error or a conflict. */
async function saveAndClose() {
  await editor.value?.finishUploads()
  const isSaved = await save()
  if (isSaved) await closeEditor()
}

async function resolveConflict(chosenText: string) {
  const isSaved = await draft.resolveConflict(chosenText)
  if (isSaved) isEditing.value = false
}

async function cancelEditing() {
  if (isNewPage(path.value)) {
    const isConfirmed = isUntouched() || (await confirmDiscardNewPage(pageInfo.value.title))
    if (isConfirmed) await discardNewPage(space, path.value)
    return
  }

  const isConfirmed = draft.isSaved || (await confirmDiscardChanges())
  if (!isConfirmed) return
  void draft.discard()
  await closeEditor()
  emit('cancel')
}

function confirmDiscardChanges() {
  return openConfirmation({
    title: 'Discard changes?',
    text: 'The page returns to the last saved version.',
    button: 'Discard',
    isDangerous: true,
  })
}

// ---- git ----

const { conflict: gitConflict, ...gitConflictActions } = useGitConflict(space, path)

async function openGitConflict() {
  if (!draft.isSaved) {
    showError('Save or cancel your changes first.')
    return
  }
  await gitConflictActions.open()
  isEditing.value = false
}

function editOnBranch() {
  return editOnNewBranch(space, space.git.findOpenBranch(path.value)!)
}

// ---- the contents list ----

function getOpenLineAt(top: number) {
  if (editor.value) return editor.value.getLineAt(top)
  const page = getRenderedPage()
  return page ? getLineAt(page, top) : 0
}

function openHeading(heading: PageHeading) {
  if (editor.value) {
    editor.value.goToLine(heading.line)
    return
  }
  location.hash = heading.id
  pageBody.value?.showHeadingInAddress() // also when it was in the address already
}

// ---- comments and history ----

const areCommentsVisible = ref(false)
const openCommentCount = ref(0)
const quote = ref('')
const isHistoryOpen = ref(false)

/** With selected text the comments stay open, for a new one about it. */
function toggleComments() {
  quote.value = getSelection()?.toString().trim() ?? ''
  areCommentsVisible.value = !areCommentsVisible.value || quote.value !== ''
}

function openHistory() {
  isHistoryOpen.value = true
}

// ---- keys, and leaving the page ----

onMounted(() => {
  addEventListener('keydown', onKeydown)
  addEventListener('beforeunload', onBeforeUnload)
})

/** ?edit=1 opens the editor, and ?history=1 the history. */
watch(() => route.query, async ({ edit, history }) => {
  const isOtherPage = space.currentPath.value !== path.value && !edit // the page is being left
  if ((!edit && !history) || isOtherPage) return
  if (edit) startEditing()
  if (history) openHistory()
  await router.replace({ path: route.path })
}, { immediate: true, flush: 'post' })

onBeforeUnmount(() => {
  removeEventListener('keydown', onKeydown)
  removeEventListener('beforeunload', onBeforeUnload)

  if (isUntouched()) {
    deleteUnsavedDraft(space.slug, path.value)
  } else if (getUnsavedDraft(space.slug, path.value)) {
    showMessage(`Your changes to ${pageInfo.value.title} aren’t saved. This browser keeps them as a draft.`)
  }
})

function onKeydown(event: KeyboardEvent) {
  const isSaveShortcut = event.key === 's' && (event.ctrlKey || event.metaKey)
  if (isSaveShortcut && isEditing.value) {
    event.preventDefault()
    void save()
  }
}

/** Makes the browser ask before it closes a tab with unsaved changes. */
function onBeforeUnload(event: BeforeUnloadEvent) {
  if (!draft.isSaved && !isUntouched()) event.preventDefault()
}
</script>

<template>
  <PageToolbar
    :is-editing="isEditing"
    :has-changes="hasChanges"
    :can-edit="canEdit"
    :can-edit-on-branch="canEditOnBranch"
    :has-panels="isOnServer"
    :open-comment-count="openCommentCount"
    :are-comments-visible="areCommentsVisible"
    @edit="startEditing"
    @edit-on-branch="editOnBranch"
    @done="cancelEditing"
    @toggle-comments="toggleComments"
    @open-history="openHistory"
    @open-menu="entry && openMenu($event, getPageMenu(space, entry))"
  />

  <div class="note">
    <div ref="column" class="column">
      <PageInfoLine :path="path" :text="settledText" :version="note.version" @open-git-conflict="openGitConflict" />
      <ConflictView
        v-if="draft.state === 'conflict'"
        :segments="draft.mergeSegments"
        @resolve="resolveConflict"
        @back="draft.postponeConflict()"
      />
      <ConflictView
        v-else-if="gitConflict && !isEditing"
        :segments="gitConflict.segments"
        :names="{ mine: 'In this space', theirs: 'In git' }"
        back-label="Not now"
        @resolve="gitConflictActions.resolve"
        @back="gitConflictActions.close"
      />
      <Editor
        v-else-if="isEditing"
        ref="editor"
        :text="draft.text"
        :location="pageLocation"
        :place="place"
        :is-place-clicked="isPlaceClicked"
        :get-link-targets="() => space.getLinkTargets(path)"
        :upload="space.api.uploadFile"
        @change="draft.edit($event)"
        @close="cancelEditing"
        @error="showError"
      />
      <RenderedPage
        v-else-if="renderedPage"
        ref="pageBody"
        :html="renderedPage.html"
        :pages-address="pageLocation.pagesAddress"
        :can-edit="canEdit"
        @dblclick="startEditingAt"
      />
      <PageProblems v-if="isEditing" :text="settledText" />
      <FolderContents v-if="folder && !isEditing" :folder="folder" />
      <SaveBar
        v-if="isEditing && hasChanges && draft.state !== 'conflict'"
        :draft-state="draft.state"
        :error-message="draft.errorMessage"
        @cancel="cancelEditing"
        @save="saveAndClose"
      />
    </div>

    <aside :class="{ 'comments-open': areCommentsVisible }">
      <!-- Hidden instead of removed, because it counts the comments for the button at the top. -->
      <CommentList
        v-if="isOnServer"
        v-show="areCommentsVisible"
        :path="path"
        :quote="quote"
        @open-count-change="openCommentCount = $event"
        @close="areCommentsVisible = false"
      />
      <div v-if="!areCommentsVisible" class="beside">
        <Outline :headings="pageInfo.headings" :get-line-at="getOpenLineAt" @open="openHeading" />
        <RecentChanges v-if="folder" :folder="folder.path" />
      </div>
    </aside>
  </div>

  <Transition name="panel">
    <HistoryPanel v-if="isHistoryOpen" :path="path" @close="isHistoryOpen = false" />
  </Transition>
</template>

<style scoped src="./page-layout.css"></style>
<style scoped>
.beside { position: sticky; top: 4.5rem; display: grid; gap: 2rem; }

@media (max-width: 1050px) {
  /* There is no space beside the page, so the comments cover it. */
  .note > aside.comments-open {
    position: fixed;
    z-index: 2;
    inset: var(--bar) 0 0 auto;
    width: min(24rem, 100vw);
    padding: 0 1rem;
    border-left: 1px solid var(--line);
    background: var(--paper);
    box-shadow: var(--shadow);
    animation: slide-in 0.2s ease-out;
  }
}
</style>
