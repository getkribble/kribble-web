import { onBeforeUnmount, reactive, ref, watch } from 'vue'
import type { Note, NoteChanged } from '../api'
import { getPageInfo, mergeTexts } from '../engine'
import { getFileName, getFolder } from '../paths'
import { me } from '../session'
import type { SpaceState } from '../space/space'
import { showError } from '../ui/messages'
import { TYPING_PAUSE_MS } from '../ui/typing-pause'
import { Draft } from './draft'
import {
  deleteUnsavedDraft,
  getUnsavedDraft,
  isNewPage,
  NEW_PAGE_TEXT,
  storeUnsavedDraft,
} from './unsaved-drafts'

/** `onPathChange` is called when the page gets a new file name. */
export function usePageDraft(space: SpaceState, note: Note, onPathChange: (path: string) => void) {
  const unsavedDraft = getUnsavedDraft(space.slug, note.path)
  const path = ref(note.path)

  const draft = reactive(new Draft(
    unsavedDraft?.text ?? note.text,
    unsavedDraft?.base ?? { text: note.text, version: note.version },
    { load: () => space.api.getNote(path.value), save: saveToServer, merge: mergeTexts },
  ))

  // ---- in localStorage ----

  let storeTimer: ReturnType<typeof setTimeout> | undefined
  // Synchronous, because the user may leave the page right after a key.
  watch(() => [draft.text, draft.base], updateStoredDraft, { flush: 'sync' })

  /** Stores the text when typing pauses, because storing a long page is too slow for every key. */
  function updateStoredDraft() {
    clearTimeout(storeTimer)
    storeTimer = undefined
    if (draft.isSaved) deleteUnsavedDraft(space.slug, path.value)
    else storeTimer = setTimeout(storeWaitingDraft, TYPING_PAUSE_MS)
  }

  function storeWaitingDraft() {
    if (storeTimer === undefined) return
    clearTimeout(storeTimer)
    storeTimer = undefined

    // New pages are stored from the start, so without a draft the page was discarded.
    const isThrownAway = isNewPage(path.value) && !getUnsavedDraft(space.slug, path.value)
    if (!isThrownAway) storeUnsavedDraft(space.slug, path.value, { text: draft.text, base: draft.base })
  }

  // Phones may end an app in the background without another event.
  addEventListener('pagehide', storeWaitingDraft)
  document.addEventListener('visibilitychange', storeWaitingDraft)
  onBeforeUnmount(() => {
    storeWaitingDraft()
    removeEventListener('pagehide', storeWaitingDraft)
    document.removeEventListener('visibilitychange', storeWaitingDraft)
  })

  // ---- saving ----

  /** True when everything is on the server. */
  async function save() {
    if (isUntouched()) return false
    const isSaved = await draft.save()
    if (isSaved) await renameUntitledFile()
    return isSaved
  }

  /** Called by the draft. A new page's file is named after its title. */
  async function saveToServer(newText: string, baseVersion: number) {
    if (!isNewPage(path.value)) return space.api.saveNote(path.value, newText, baseVersion)

    const saved = await space.saveNewNote(getFolder(path.value), newText)
    deleteUnsavedDraft(space.slug, path.value)
    changePath(saved.path)
    return { version: saved.version }
  }

  /**
   * Renames a page that was saved without a title once it has one. Other files keep their name when the title
   * changes, because of links from elsewhere.
   */
  async function renameUntitledFile() {
    const isUntitledFile = /^Untitled( \d+)?\.md$/.test(getFileName(path.value))
    const hasTitle = getPageInfo(draft.text, 'Untitled.md').title !== 'Untitled'
    if (!isUntitledFile || !hasTitle) return

    try {
      changePath(await space.renameNoteToTitle(path.value, draft.text))
      await draft.refresh() // moving a page creates a new version
    } catch (error) {
      showError(error)
    }
  }

  function changePath(newPath: string) {
    path.value = newPath
    onPathChange(newPath)
  }

  // ---- changes on the server ----

  space.listenToEvents({
    onConnect() {
      // The page may have changed while there was no connection.
      if (!isNewPage(path.value)) void draft.refresh()
    },

    onNoteChanged(change: NoteChanged) {
      if (change.path !== path.value) return

      const isByUs = change.by === me.value?.user?.userId
      const isGone = change.version === 0
      if (isGone) {
        if (!isByUs) showError('Someone moved or deleted this page.')
        return
      }

      const isOurSave = isByUs && change.version <= draft.base.version
      if (!isOurSave) void draft.handleServerVersion(change.version)
    },
  })

  /** True for a new page without any input. */
  function isUntouched() {
    return isNewPage(path.value) && !draft.text.replace(NEW_PAGE_TEXT, '').trim()
  }

  return {
    draft,
    path,
    /** True when the page opened with changes from an earlier visit. */
    isRestored: unsavedDraft !== null,
    isUntouched,
    save,
  }
}
