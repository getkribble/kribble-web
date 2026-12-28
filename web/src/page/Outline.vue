<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, onMounted, ref, useTemplateRef, watch } from 'vue'
import type { PageHeading } from '../engine'

const props = defineProps<{
  headings: PageHeading[]
  /** The line of the page's text at a height of the window. */
  getLineAt: (top: number) => number
}>()
const emit = defineEmits<{ open: [heading: PageHeading] }>()

const MAX_LEVEL = 4
/** The height of the line that is being read. A clicked heading ends up slightly above it. */
const READING_HEIGHT = 100

const entries = computed(() => {
  const headings = props.headings.filter((heading, index) => {
    const isPageTitle = index === 0 && heading.level === 1
    return !isPageTitle && heading.level <= MAX_LEVEL
  })
  const topLevel = Math.min(...headings.map((heading) => heading.level))

  /** The current number of each depth. */
  const counts: number[] = []
  return headings.map((heading) => {
    const depth = heading.level - topLevel
    counts.length = depth + 1
    // A skipped level counts as 1.
    for (let outer = 0; outer < depth; outer++) counts[outer] ??= 1
    counts[depth] = (counts[depth] ?? 0) + 1
    return { heading, depth, number: counts.join('.') }
  })
})

// ---- the current heading ----

const outline = useTemplateRef<HTMLElement>('outline')
/** Undefined above the first heading. */
const currentId = ref<string>()

function updateCurrentHeading() {
  const line = props.getLineAt(READING_HEIGHT)
  // The last part of a page may be too short to reach the top of the window.
  const isAtEnd = scrollY > 0 && innerHeight + scrollY >= document.documentElement.scrollHeight - 1
  const current = isAtEnd ? entries.value.at(-1) : entries.value.findLast(({ heading }) => heading.line <= line)
  currentId.value = current?.heading.id
}

onMounted(() => addEventListener('scroll', updateCurrentHeading, { passive: true }))
onBeforeUnmount(() => removeEventListener('scroll', updateCurrentHeading))
watch(() => props.headings, updateCurrentHeading, { immediate: true, flush: 'post' })

watch(currentId, async () => {
  await nextTick()
  const link = outline.value?.querySelector<HTMLElement>('[aria-current]')
  if (!link) return
  const { scrollTop, clientHeight } = outline.value!
  const isVisible = link.offsetTop >= scrollTop && link.offsetTop + link.offsetHeight <= scrollTop + clientHeight
  if (!isVisible) outline.value!.scrollTop = link.offsetTop - clientHeight / 2
})
</script>

<template>
  <nav v-if="entries.length > 1" ref="outline" class="outline" aria-label="On this page">
    <a
      v-for="{ heading, depth, number } in entries"
      :key="heading.id"
      :href="`#${heading.id}`"
      :aria-current="heading.id === currentId ? 'location' : undefined"
      :class="{ top: depth === 0 }"
      :style="{ '--depth': depth }"
      @click.prevent="emit('open', heading)"
    >
      <span class="number">{{ number }}</span>{{ heading.text }}
    </a>
  </nav>
</template>

<style scoped>
.outline {
  position: relative; /* offsetTop of the links is relative to this */
  max-height: calc(100dvh - 6rem);
  overflow-y: auto;
}

a {
  display: block;
  padding: 0.25rem 0 0.25rem calc(1rem + var(--depth) * 0.75rem);
  border-left: 1px solid rgb(var(--ink) / 0.08);
  overflow: hidden;
  font-size: 12.5px;
  text-overflow: ellipsis;
  white-space: nowrap;
  color: var(--text-quiet);
}

a:hover { color: var(--text); }
a.top { color: var(--text-soft); }
a.top:hover { color: var(--accent-text); }
a[aria-current] { border-left-color: var(--accent); box-shadow: inset 1px 0 var(--accent); color: var(--accent-text); }

.number {
  display: inline-block;
  min-width: 1.75rem;
  font-size: 12px;
  font-variant-numeric: tabular-nums;
  color: var(--text-faint);
}

a[aria-current] .number { color: inherit; }

@media (max-width: 1050px) {
  .outline { display: none; }
}
</style>
