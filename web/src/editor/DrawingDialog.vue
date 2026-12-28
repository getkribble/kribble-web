<script setup lang="ts">
import { defaultKeymap, history, historyKeymap, indentWithTab } from '@codemirror/commands'
import { EditorState } from '@codemirror/state'
import { Decoration, EditorView, keymap } from '@codemirror/view'
import { computed, onBeforeUnmount, onMounted, ref, useTemplateRef } from 'vue'
import { toggleZoom } from '../page-ui'
import { findColouredCode, type PageLocation, renderHtml } from '../engine'
import { vPageHtml } from '../page/page-html'
import PageProblems from '../page/PageProblems.vue'
import { useKeyboardHeight } from '../ui/phone-keyboard'
import { useSettledText } from '../ui/typing-pause'
import type { DrawingText } from './drawing-text'

const props = defineProps<{ drawing: DrawingText; location: PageLocation }>()
const emit = defineEmits<{ change: [text: string]; close: [] }>()

const { language, openingFence } = props.drawing
const [fence] = /^[`~]+/.exec(openingFence)!
const name = openingFence.slice(fence.length)
const text = ref(props.drawing.text)
const pageText = computed(() => `${openingFence}\n${text.value}\n${fence}`)
const settledText = useSettledText(() => pageText.value)

const dialog = useTemplateRef<HTMLDialogElement>('dialog')
const container = useTemplateRef<HTMLElement>('container')
let view: EditorView | undefined
const keyboardHeight = useKeyboardHeight()

onMounted(() => {
  dialog.value!.showModal()
  view = new EditorView({ parent: container.value!, state: createState() })
  view.focus()
})

onBeforeUnmount(() => view?.destroy())

function createState() {
  return EditorState.create({
    doc: text.value,
    selection: { anchor: text.value.length },
    extensions: [
      history(),
      keymap.of([...historyKeymap, ...defaultKeymap, indentWithTab]),
      EditorView.lineWrapping,
      EditorView.contentAttributes.of({ 'aria-label': `Text of the ${language}`, spellcheck: 'false' }),
      EditorView.decorations.compute(['doc'], getColours),
      EditorView.updateListener.of(({ docChanged, state }) => {
        if (!docChanged) return
        text.value = state.doc.toString()
        emit('change', text.value)
      }),
    ],
  })
}

/** The page has already loaded what the engine needs for this. */
function getColours({ doc }: EditorState) {
  const colours = findColouredCode(language, doc.toString())
  return Decoration.set(colours.map(({ from, to, class: name }) => Decoration.mark({ class: name }).range(from, to)))
}
</script>

<template>
  <dialog
    ref="dialog"
    class="full-screen drawing"
    :aria-label="name"
    :style="{ height: `calc(100dvh - ${keyboardHeight}px)` }"
    @cancel.prevent="emit('close')"
  >
    <section class="text">
      <header class="meta">{{ name }}</header>
      <div ref="container" class="lines" />
      <PageProblems :text="settledText" :lines-before="1" class="mistakes" />
    </section>
    <div class="page picture-side">
      <div v-page-html="renderHtml(pageText, location)" class="picture-pane" @click="toggleZoom" />
    </div>
    <button class="full-screen-close" title="Back to the page (Esc)" aria-label="Close" @click="emit('close')" />
  </dialog>
</template>

<style scoped>
.drawing[open] { display: grid; grid-template-columns: minmax(20rem, 2fr) 5fr; color: inherit; }

.text {
  display: flex;
  flex-direction: column;
  min-height: 0;
  border-right: 1px solid var(--line);
  background: var(--side);
}

header { padding: 1.1rem 1.25rem 0.75rem; }
.lines { flex: 1; min-height: 0; overflow: auto; font-size: 14px; }
.lines :deep(.cm-editor) { height: 100%; outline: none; }
.lines :deep(.cm-scroller) { font: 14px/1.6 var(--page-mono); font-variant-ligatures: none; }
.lines :deep(.cm-content) { padding: 0 0 2rem; caret-color: var(--text); }
.lines :deep(.cm-line) { padding: 0 1.25rem; }
.mistakes { flex: none; max-height: 40%; margin: 0.75rem; overflow: auto; }
.picture-side { min-width: 0; min-height: 0; }

/* On a phone the picture is above its text, and the keyboard below. */
@media (max-width: 820px) {
  .drawing[open] { grid-template: 45% 1fr / 1fr; }
  .picture-side { order: -1; border-bottom: 1px solid var(--line); }
  .text { border-right: 0; }
  .lines, .lines :deep(.cm-scroller) { font-size: 16px; }
}
</style>
