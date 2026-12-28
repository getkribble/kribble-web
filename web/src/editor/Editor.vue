<script setup lang="ts">
import { autocompletion, completionKeymap } from '@codemirror/autocomplete'
import { defaultKeymap, history, historyKeymap, indentWithTab } from '@codemirror/commands'
import { highlightSelectionMatches, searchKeymap } from '@codemirror/search'
import { Annotation, type ChangeSpec, EditorState } from '@codemirror/state'
import { EditorView, keymap, placeholder, type ViewUpdate } from '@codemirror/view'
import { nextTick, onBeforeUnmount, onMounted, shallowRef, useTemplateRef, watch } from 'vue'
import { diffLines, type PageLocation } from '../engine'
import { getColumn, type PagePlace } from '../page/page-place'
import { codeColours } from './code-colours'
import { isBlockWidget } from './decorations'
import { type DrawingText, readDrawing, toPageText } from './drawing-text'
import DrawingDialog from './DrawingDialog.vue'
import { keepParagraphsApart } from './line-breaks'
import { createLinkCompletion, type LinkTarget } from './link-completion'
import { markdownKeymap } from './markdown-keymap'
import { getEditorSyntaxRanges, pageLocation, pageStateExtension } from './page-state'
import { createPasteHandler } from './pasting'
import { updateSteadily } from './steady-cursor'
import { type UploadFile, uploadMarks, Uploads } from './uploads'
import { drawingOpened } from './widgets'

const props = defineProps<{
  text: string
  location: PageLocation
  /** The initial position of the cursor and its line on the screen. */
  place: PagePlace | null
  /** True to start at the exact position, also in a table or tabs. */
  isPlaceClicked: boolean
  getLinkTargets: () => LinkTarget[]
  upload: UploadFile
}>()
const emit = defineEmits<{ change: [text: string]; error: [message: string]; close: [] }>()

const container = useTemplateRef<HTMLElement>('container')
let view: EditorView | undefined
const uploads = new Uploads(props.location.path, props.upload, showError)

// With spell checking, iPhones turn -- into a dash and quotes into curly ones, which breaks
// tables, diagrams and code.
const hasSpellCheck = !matchMedia('(pointer: coarse)').matches

/** The least distance of the cursor's line to the window edges, which are covered by bars. */
const COVERED_SPACE = { top: 64, bottom: 68 }

/** Marks a change from outside, such as one that another user saved. */
const isExternalChange = Annotation.define<boolean>()

onMounted(() => {
  const { place } = props
  const state = createState()
  view = new EditorView({
    parent: container.value!,
    state: state.update({ selection: { anchor: getFirstCursorPosition(state) } }).state,
    scrollTo: place ? scrollToLine(state, place) : undefined,
    dispatchTransactions: updateSteadily,
  })
  view.focus()
})

onBeforeUnmount(() => view?.destroy())

function createState() {
  return EditorState.create({
    doc: props.text,
    extensions: [
      // Links are inactive in the editor, because a click opens the text.
      pageLocation.of({ ...props.location, pagesAddress: '#' }),
      pageStateExtension,
      codeColours,
      history(),
      keepParagraphsApart,
      highlightSelectionMatches(),
      autocompletion({ override: [createLinkCompletion(props.getLinkTargets)] }),
      uploadMarks,
      createPasteHandler(uploads, showError),
      keymap.of([
        ...completionKeymap,
        ...markdownKeymap,
        ...searchKeymap,
        ...historyKeymap,
        { key: 'Escape', run: close },
        ...defaultKeymap,
        indentWithTab,
      ]),
      placeholder('Write'),
      EditorView.lineWrapping,
      EditorView.scrollMargins.of(() => COVERED_SPACE),
      EditorView.contentAttributes.of({ 'aria-label': 'Page text', spellcheck: String(hasSpellCheck) }),
      EditorView.updateListener.of((update) => {
        const isExternal = update.transactions.some((transaction) => transaction.annotation(isExternalChange))
        if (update.docChanged && !isExternal) emit('change', update.state.doc.toString())
        followDrawing(update)
      }),
    ],
  })
}

function getFirstCursorPosition(state: EditorState) {
  // With only a title, the cursor goes to the end.
  const isOnlyTitle = /^# .*\s*$/.test(props.text)
  if (isOnlyTitle) return state.doc.length
  if (!props.place) return 0

  const line = getPlaceLine(state, props.place)
  if (props.isPlaceClicked) return line.from + getColumn(line.text, props.place.textBefore)
  return skipBlockWidgets(state, line.from)
}

/** Returns the first line after a table or tabs, because the cursor would turn them into text. */
function skipBlockWidgets(state: EditorState, position: number) {
  for (const range of getEditorSyntaxRanges(state)) {
    const isInRange = range.from <= position && position <= range.to
    if (isInRange && isBlockWidget(range)) position = Math.min(range.to + 1, state.doc.length)
  }
  return position
}

function scrollToLine(state: EditorState, place: PagePlace) {
  const yMargin = place.top - COVERED_SPACE.top // the editor adds that itself
  return EditorView.scrollIntoView(getPlaceLine(state, place).from, { y: 'start', yMargin })
}

function getPlaceLine(state: EditorState, place: PagePlace) {
  return state.doc.line(Math.min(place.line, state.doc.lines))
}

/** The line of the cursor, or the first one below `top` when the cursor is off the screen. */
function getPlaceBelow(top: number): PagePlace | null {
  if (!view) return null
  const cursor = view.state.selection.main.head
  const cursorTop = view.coordsAtPos(cursor)?.top
  if (cursorTop !== undefined && cursorTop >= top && cursorTop < innerHeight) {
    return { line: view.state.doc.lineAt(cursor).number, textBefore: '', top: cursorTop }
  }
  const block = view.lineBlockAtHeight(top - view.documentTop)
  return { line: view.state.doc.lineAt(block.from).number, textBefore: '', top: block.top + view.documentTop }
}

function getLineAt(top: number) {
  if (!view) return 0
  // Forcing the editor to measure while the user types would lose the letter that it is about to read.
  const height = top - view.documentTop
  const block = view.viewportLineBlocks.findLast((block) => block.top <= height)
  return block ? view.state.doc.lineAt(block.from).number : 0
}

function goToLine(number: number) {
  const line = view!.state.doc.line(Math.min(number, view!.state.doc.lines))
  view!.dispatch({
    selection: { anchor: line.to },
    effects: EditorView.scrollIntoView(line.from, { y: 'start', yMargin: 16 }),
  })
  view!.focus()
}

function showError(message: string) {
  emit('error', message)
}

defineExpose({ getPlaceBelow, getLineAt, goToLine, finishUploads: () => uploads.finish() })

// ---- a diagram or chart on the whole screen ----

const openDrawing = shallowRef<DrawingText | null>(null)

function followDrawing({ state, changes, docChanged, transactions }: ViewUpdate) {
  for (const effect of transactions.flatMap((transaction) => transaction.effects)) {
    if (effect.is(drawingOpened)) openDrawing.value = readDrawing(state, effect.value) ?? null
  }
  const drawing = openDrawing.value
  if (!drawing || !docChanged) return

  // The dialog has its own copy of the text, so it closes when another user saved a different one.
  const isExternal = transactions.some((transaction) => transaction.annotation(isExternalChange))
  if (isExternal && changes.touchesRange(drawing.from, drawing.to)) openDrawing.value = null
  else openDrawing.value = { ...drawing, from: changes.mapPos(drawing.from, -1), to: changes.mapPos(drawing.to, 1) }
}

function changeDrawing(text: string) {
  const { from, to } = openDrawing.value!
  view!.dispatch({ changes: { from, to, insert: toPageText(openDrawing.value!, text) }, userEvent: 'input' })
}

async function closeDrawing() {
  openDrawing.value = null
  await nextTick() // elements behind an open dialog can't have the focus
  view?.focus()
}

function close() {
  emit('close')
  return true
}

// Changes only the lines that differ, so that the cursor stays in place.
watch(() => props.text, (newText) => {
  if (!view) return
  const currentText = view.state.doc.toString()
  if (newText === currentText) return
  view.dispatch({ changes: getChanges(currentText, newText), annotations: isExternalChange.of(true) })
})

function getChanges(from: string, to: string) {
  const changes: ChangeSpec[] = []
  let position = 0
  for (const segment of diffLines(from, to)) {
    const end = position + segment.text.length
    if (segment.kind === 'added') {
      changes.push({ from: position, insert: segment.text })
    } else if (segment.kind === 'removed') {
      changes.push({ from: position, to: end })
      position = end
    } else {
      position = end
    }
  }
  return changes
}
</script>

<template>
  <div ref="container" class="editor" />
  <DrawingDialog v-if="openDrawing" :drawing="openDrawing" :location="location" @change="changeDrawing" @close="closeDrawing" />
</template>
