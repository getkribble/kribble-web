<script setup lang="ts">
import { FileText } from '@lucide/vue'
import { onMounted, ref } from 'vue'
import type { DeletedNote } from '../api'
import { formatTimeAgo } from '../format'
import { router } from '../router'
import { useSpace } from './space'

const space = useSpace()
const deletedNotes = ref<DeletedNote[]>([])

onMounted(async () => {
  deletedNotes.value = await space.api.getTrash()
})

async function restore(id: string) {
  const { path } = await space.api.restoreNote(id)
  await space.load()
  await router.push(space.getPageAddress(path))
}
</script>

<template>
  <div class="trash">
    <p class="meta">{{ space.details.value?.name }}</p>
    <h1 class="title">Trash</h1>
    <p class="subtitle">Deleted pages are kept for 30 days.</p>
    <ul v-if="deletedNotes.length > 0" class="rows">
      <li v-for="note in deletedNotes" :key="note.id" class="row">
        <FileText class="icon quiet" />
        <span class="grow">
          <strong class="truncate">{{ note.title }}</strong>
          <span class="meta truncate">{{ note.path }} · deleted {{ formatTimeAgo(note.deletedAt) }}</span>
        </span>
        <button class="button" @click="restore(note.id)">Restore</button>
      </li>
    </ul>
    <p v-else class="empty quiet">It’s empty.</p>
  </div>
</template>

<style scoped>
.trash { max-width: var(--page-width); margin: 0 auto; padding: 2.5rem 1.5rem 4rem; }
.title { margin: 0.75rem 0 0.5rem; }
.rows, .empty { margin-top: 2rem; }
.rows .row { gap: 0.75rem; padding: 0.65rem 0.25rem; }
strong { display: block; font-size: 13.5px; font-weight: 500; }
.row .meta { display: block; text-transform: none; letter-spacing: 0; }
.empty { padding: 2.5rem 0; border-top: 1px solid var(--line); text-align: center; }
</style>
