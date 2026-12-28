<script setup lang="ts">
import { computed } from 'vue'
import { diffLines, type LineChange } from '../engine'

const props = defineProps<{ from: string; to: string }>()

const CONTEXT_LINES = 3

const segments = computed(() => {
  const allSegments = diffLines(props.from, props.to)
  return allSegments.map((segment, index) => ({
    kind: segment.kind,
    text: getVisibleText(segment, { isFirst: index === 0, isLast: index === allSegments.length - 1 }),
  }))
})

function getVisibleText(segment: LineChange, { isFirst, isLast }: { isFirst: boolean; isLast: boolean }) {
  const text = segment.text.replace(/\n$/, '')
  const lines = text.split('\n')
  const isShort = lines.length <= CONTEXT_LINES * 2
  if (segment.kind !== 'same' || isShort) return text

  const linesAfterChange = isFirst ? [] : lines.slice(0, CONTEXT_LINES)
  const linesBeforeChange = isLast ? [] : lines.slice(-CONTEXT_LINES)
  return [...linesAfterChange, '⋯', ...linesBeforeChange].join('\n')
}
</script>

<template>
  <!-- Line breaks in a <pre> are significant, so the tags stay close together. -->
  <pre class="diff"><span v-for="(segment, i) in segments" :key="i" :class="segment.kind">{{ segment.text }}
</span></pre>
</template>

<style scoped>
.diff {
  margin: 0;
  padding: 0.8rem 0;
  border: 1px solid var(--line);
  border-radius: 0.5rem;
  background: var(--soft);
  font: 12.5px/1.65 var(--page-mono);
  font-variant-ligatures: none;
  white-space: pre-wrap;
  overflow-wrap: anywhere;
}

.diff > span { display: block; padding: 0 1rem; border-left: 3px solid transparent; }
.diff .same { color: var(--text-quiet); }
.diff .added { border-color: var(--good); background: color-mix(in srgb, var(--good) 11%, transparent); }
.diff .removed { border-color: var(--danger); background: color-mix(in srgb, var(--danger) 9%, transparent); }
</style>
