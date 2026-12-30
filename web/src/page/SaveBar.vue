<script setup lang="ts">
// On a phone the buttons are two icons, because there is little space above the keyboard.
import { Check, X } from '@lucide/vue'
import { computed } from 'vue'
import { useKeyboardHeight } from '../ui/phone-keyboard'
import type { DraftState } from './draft'

const props = defineProps<{
  draftState: DraftState
  /** Why the last save failed. */
  errorMessage: string
}>()
const emit = defineEmits<{ cancel: []; save: [] }>()

const stateText = computed(() => {
  if (props.draftState === 'saving') return 'Saving…'
  if (props.draftState === 'failed') return `Couldn’t save: ${props.errorMessage}`
  return 'Not saved'
})
const keyboardHeight = useKeyboardHeight()
</script>

<template>
  <div class="save-bar-space">
    <div class="save-bar floating" :style="{ '--keyboard': `${keyboardHeight}px` }">
      <span class="state" :class="draftState" role="status">{{ stateText }}</span>
      <button class="button" aria-label="Cancel" title="Discard changes (Esc)" @click="emit('cancel')">
        <X class="icon" /><span class="button-text">Cancel</span>
      </button>
      <button
        class="button accent"
        aria-label="Save"
        title="Save and close (Ctrl+S saves without closing)"
        :disabled="draftState === 'saving'"
        @click="emit('save')"
      >
        <Check class="icon" /><span class="button-text">Save</span>
      </button>
    </div>
  </div>
</template>

<style scoped>
/* Covers the page and a part of the space below it, so that the bar stays at the same place on the screen. */
.save-bar-space {
  position: absolute;
  z-index: 1;
  inset: 0 0 -4.75rem;
  display: flex;
  align-items: flex-end;
  justify-content: center;
  pointer-events: none;
}

.save-bar {
  position: sticky;
  bottom: calc(1.25rem + var(--keyboard));
  display: flex;
  align-items: center;
  gap: 0.5rem;
  max-width: 100%;
  padding: 0.4rem 0.4rem 0.4rem 1.1rem;
  border-radius: 0.9rem;
  pointer-events: auto;
  animation: appear 0.16s ease-out;
}

.state { min-width: 0; margin-right: 0.75rem; font-size: 13px; color: var(--text-quiet); }
.state.failed { color: var(--danger); }
.button { flex: none; }

@media (max-width: 1050px) {
  .save-bar { bottom: calc(0.75rem + var(--keyboard)); }
}

@media (min-width: 821px) {
  .icon { display: none; }
}

@media (max-width: 820px) {
  .save-bar-space { justify-content: flex-end; }
  .save-bar { bottom: calc(0.5rem + var(--keyboard)); gap: 0.2rem; padding: 0.2rem; border-radius: 99px; }
  .button { width: 2.5rem; min-height: 2.5rem; padding: 0; border-color: transparent; border-radius: 50%; }
  .button-text, .state:not(.failed) { display: none; }
  .state.failed { margin: 0.3rem 0.4rem 0.3rem 0.8rem; }
}
</style>
