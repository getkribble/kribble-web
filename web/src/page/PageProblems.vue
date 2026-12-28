<script setup lang="ts">
import { computed } from 'vue'
import { getPageProblems } from '../engine'
import { formatCount } from '../format'

const { text, linesBefore = 0 } = defineProps<{
  text: string
  /** The number of hidden lines at the start of the text. */
  linesBefore?: number
}>()
const problems = computed(() => getPageProblems(text).filter(({ line }) => line > linesBefore))
</script>

<template>
  <div v-if="problems.length > 0" class="problems">
    <p class="label">{{ formatCount(problems.length, 'issue') }}</p>
    <p v-for="(problem, i) in problems" :key="i">
      <span class="meta">Line {{ problem.line - linesBefore }}</span> {{ problem.message }}
    </p>
  </div>
</template>

<style scoped>
.problems {
  display: grid;
  gap: 0.35rem;
  margin-top: 1.5rem;
  padding: 0.9rem 1.1rem;
  border: 1px solid color-mix(in srgb, var(--accent) 30%, transparent);
  border-radius: 0.75rem;
  background: color-mix(in srgb, var(--accent) 6%, transparent);
  font-size: 13px;
}

.problems .label { margin: 0; color: var(--accent-text); }
.problems .meta { margin-right: 0.5rem; }
</style>
