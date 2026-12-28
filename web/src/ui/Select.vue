<script setup lang="ts" generic="Value extends string | boolean">
import { ChevronDown } from '@lucide/vue'
import { computed } from 'vue'
import { openChoices } from './open-menu'

const props = defineProps<{
  choices: { value: Value; label: string }[]
  /** The label, when there is no <label> around it. */
  name?: string
  /** Shown for a value that isn't one of the choices. */
  placeholder?: string
}>()
const value = defineModel<Value>({ required: true })

const chosenLabel = computed(() => {
  const chosen = props.choices.find((choice) => choice.value === value.value)
  return chosen?.label ?? props.placeholder ?? ''
})

function openList(event: MouseEvent) {
  openChoices(event, props.choices.map((choice) => ({
    label: choice.label,
    isChosen: choice.value === value.value,
    action: () => (value.value = choice.value),
  })))
}
</script>

<template>
  <button
    type="button"
    class="input select"
    aria-haspopup="menu"
    :aria-label="name && `${name}: ${chosenLabel}`"
    @click="openList"
  >
    <span class="truncate grow">{{ chosenLabel }}</span>
    <ChevronDown class="icon small" />
  </button>
</template>

<style scoped>
.select { display: flex; align-items: center; gap: 0.5rem; }
.icon { color: var(--text-quiet); }
</style>
