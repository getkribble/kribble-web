<script setup lang="ts">
// Shows only the conflicts. Everything else is already merged.
import { computed, ref } from 'vue'
import type { MergeSegment } from '../engine'
import { formatCount } from '../format'

type Choice = 'mine' | 'theirs' | 'both'

const props = withDefaults(defineProps<{
  segments: MergeSegment[]
  /** The labels of the two sides. */
  names?: { mine: string; theirs: string }
  backLabel?: string
}>(), {
  names: () => ({ mine: 'Yours', theirs: 'Theirs' }),
  backLabel: 'Back to editing',
})
const emit = defineEmits<{ resolve: [text: string]; back: [] }>()

const CONTEXT_LINES = 2
const SIDES = ['mine', 'theirs'] as const

/** Choices by segment index. */
const choices = ref<Record<number, Choice>>({})

const conflicts = computed(() =>
  props.segments
    .map((segment, index) => ({ ...segment, index, textBefore: getTextBefore(index) }))
    .filter((segment) => segment.isConflict))
const openChoiceCount = computed(() => conflicts.value.filter(({ index }) => !choices.value[index]).length)

function getTextBefore(index: number) {
  const text = props.segments[index - 1]?.text ?? ''
  return text.trimEnd().split('\n').slice(-CONTEXT_LINES).join('\n').trim()
}

function isChosen(index: number, side: 'mine' | 'theirs') {
  return choices.value[index] === side || choices.value[index] === 'both'
}

function getResolvedText(segment: MergeSegment, choice: Choice | undefined) {
  if (!segment.isConflict) return segment.text
  if (choice === 'mine') return segment.mine
  if (choice === 'theirs') return segment.theirs

  // Both, one below the other. The last line of a page may have no line break.
  const needsLineBreak = segment.mine !== '' && !segment.mine.endsWith('\n')
  return segment.mine + (needsLineBreak ? '\n' : '') + segment.theirs
}

function save() {
  const text = props.segments.map((segment, index) => getResolvedText(segment, choices.value[index])).join('')
  emit('resolve', text)
}
</script>

<template>
  <section class="sheet" role="alert">
    <div>
      <h2>Conflicting changes</h2>
      <p class="quiet">
        The same lines were changed twice. Choose which version to keep. All other changes are already merged.
      </p>
    </div>
    <div v-for="(conflict, i) in conflicts" :key="conflict.index" class="conflict">
      <pre v-if="conflict.textBefore" class="before">{{ conflict.textBefore }}</pre>
      <div class="sides" role="radiogroup" :aria-label="`Place ${i + 1}`">
        <label
          v-for="side in SIDES"
          :key="side"
          class="side"
          :class="{ chosen: isChosen(conflict.index, side) }"
        >
          <span class="row">
            <input v-model="choices[conflict.index]" type="radio" :name="`conflict-${conflict.index}`" :value="side" />
            {{ names[side] }}
          </span>
          <pre>{{ conflict[side].trimEnd() || '(removed)' }}</pre>
        </label>
      </div>
      <label class="row both">
        <input v-model="choices[conflict.index]" type="radio" :name="`conflict-${conflict.index}`" value="both" />
        Keep both, {{ names.mine.toLowerCase() }} first
      </label>
    </div>
    <footer>
      <button class="button" @click="emit('back')">{{ backLabel }}</button>
      <span class="grow end">{{ openChoiceCount > 0 ? `${formatCount(openChoiceCount, 'choice')} left` : '' }}</span>
      <button class="button accent" :disabled="openChoiceCount > 0" @click="save">Save</button>
    </footer>
  </section>
</template>

<style scoped>
.conflict { display: grid; gap: 0.6rem; }

pre {
  margin: 0;
  font: 12.5px/1.65 var(--page-mono);
  font-variant-ligatures: none;
  white-space: pre-wrap;
  overflow-wrap: anywhere;
}

.before { padding-left: 0.9rem; color: var(--text-faint); }
.sides { display: grid; grid-template-columns: repeat(auto-fit, minmax(15rem, 1fr)); gap: 0.75rem; }

.side {
  display: grid;
  align-content: start;
  gap: 0.5rem;
  padding: 0.7rem 0.9rem;
  border: 1px solid var(--line);
  border-radius: 0.65rem;
  background: var(--soft);
  cursor: pointer;
}

.side:hover { border-color: rgb(var(--ink) / 0.2); }
.side.chosen { border-color: var(--accent); background: color-mix(in srgb, var(--accent) 7%, transparent); }
.side .row { font-size: 13px; font-weight: 500; }
.both { width: max-content; font-size: 13px; color: var(--text-soft); }
.end { text-align: right; }
</style>
