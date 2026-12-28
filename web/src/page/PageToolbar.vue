<script setup lang="ts">
import { Ellipsis, GitBranchPlus, History, MessageSquare, Pencil } from '@lucide/vue'
import { computed, onBeforeUnmount, onMounted } from 'vue'
import { isPlainShortcut } from '../browser'

const props = defineProps<{
  isEditing?: boolean
  /** SaveBar has the buttons for this. */
  hasChanges?: boolean
  canEdit: boolean
  /** The page is on a read-only git branch, and can be changed on another one. */
  canEditOnBranch?: boolean
  /** False for a new page and a folder without a text, which have no comments and history. */
  hasPanels?: boolean
  openCommentCount?: number
  areCommentsVisible?: boolean
}>()

const emit = defineEmits<{
  edit: []
  editOnBranch: []
  done: []
  toggleComments: []
  openHistory: []
  openMenu: [event: MouseEvent]
}>()

const commentsLabel = computed(() => {
  return props.openCommentCount ? `Comments (${props.openCommentCount})` : 'Comments'
})

function onKeydown(event: KeyboardEvent) {
  const isEditShortcut = event.key === 'e' && isPlainShortcut(event)
  if (!isEditShortcut || !props.canEdit || props.isEditing) return
  event.preventDefault()
  emit('edit')
}
onMounted(() => addEventListener('keydown', onKeydown))
onBeforeUnmount(() => removeEventListener('keydown', onKeydown))
</script>

<template>
  <Teleport to="#bar-actions" defer>
    <template v-if="isEditing">
      <button v-if="!hasChanges" class="button" title="Stop editing (Esc)" @click="emit('done')">Done</button>
    </template>
    <button v-else-if="canEdit" class="button" title="Edit (E)" @click="emit('edit')">
      <Pencil class="icon small" />Edit
    </button>
    <button v-else-if="canEditOnBranch" class="button" title="This branch is read-only" @click="emit('editOnBranch')">
      <GitBranchPlus class="icon small" />Edit<span class="wide-only"> on a branch</span>
    </button>

    <span v-if="hasPanels" class="page-panels">
      <!-- Preventing the mousedown keeps the text selected, which becomes a quote in the comment. -->
      <button
        class="bare"
        title="Comments"
        :aria-label="commentsLabel"
        :aria-expanded="areCommentsVisible"
        @mousedown.prevent
        @click="emit('toggleComments')"
      >
        <MessageSquare class="icon small" />
        <span class="wide-only">Comments</span>
        <span v-if="openCommentCount" class="count">{{ openCommentCount }}</span>
      </button>
      <button class="bare history" title="History" @click="emit('openHistory')">
        <History class="icon small" />
        <span class="wide-only">History</span>
      </button>
    </span>
    <button class="bare square" title="More" aria-haspopup="menu" @click="emit('openMenu', $event)">
      <Ellipsis class="icon" />
    </button>
  </Teleport>
</template>

<style scoped>
.button { margin-right: 0.25rem; }

.count {
  padding: 0 0.4rem;
  border-radius: 99px;
  background: color-mix(in srgb, var(--accent) 16%, transparent);
  font-size: 11px;
  font-weight: 500;
  color: var(--accent-text);
}

.page-panels { display: flex; }

@media (pointer: coarse) {
  .button { min-height: 2.5rem; font-size: 16px; }
  .count { font-size: 12px; }
}

@media (max-width: 820px) {
  /* Also in the page's menu. */
  .history { display: none; }
}
</style>
