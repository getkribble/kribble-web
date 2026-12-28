<script setup lang="ts">
import { ChevronLeft, ChevronRight, RotateCcw, X } from '@lucide/vue'
import { onBeforeUnmount, onMounted, ref, shallowRef } from 'vue'
import type { Version } from '../api'
import { formatCount, formatDateTime } from '../format'
import { getPicture } from '../session'
import { useSpace } from '../space/space'
import Avatar from '../ui/Avatar.vue'
import { showMessage } from '../ui/messages'
import { openConfirmation } from '../ui/open-dialog'
import DiffView from './DiffView.vue'

interface OpenVersion {
  version: Version
  text: string
  /** Empty for the first version. */
  previousText: string
}

const props = defineProps<{ path: string }>()
const emit = defineEmits<{ close: [] }>()
const space = useSpace()
/** Newest first. */
const versions = ref<Version[]>([])
/** Null while the list is open. */
const openVersion = shallowRef<OpenVersion | null>(null)

onMounted(async () => {
  addEventListener('keydown', onKeydown)
  versions.value = await space.api.getVersions(props.path)
})
onBeforeUnmount(() => removeEventListener('keydown', onKeydown))

function onKeydown(event: KeyboardEvent) {
  const isDialogOpen = document.querySelector('dialog[open]') !== null
  if (event.key === 'Escape' && !isDialogOpen) emit('close')
}

async function showVersion(index: number) {
  const version = versions.value[index]!
  const [text, previousText] = await Promise.all([getText(version), getText(versions.value[index + 1])])
  openVersion.value = { version, text, previousText }
}

async function getText(version: Version | undefined) {
  if (!version) return ''
  const { text } = await space.api.getVersionText(props.path, version.version)
  return text
}

async function restore(text: string) {
  const isConfirmed = await openConfirmation({
    title: 'Restore this version?',
    text: 'It is saved as a new version. The current one stays in the history.',
    button: 'Restore',
  })
  if (!isConfirmed) return

  const currentVersion = versions.value[0]!.version
  await space.api.saveNote(props.path, text, currentVersion)
  showMessage('Version restored.')
  emit('close')
}

/** "Rev 07" */
function formatRevision(version: Version) {
  return `Version ${version.version}`
}
</script>

<template>
  <section class="panel" aria-label="History">
    <header>
      <div class="grow">
        <h2 class="title">History</h2>
        <p class="meta">{{ formatCount(versions.length, 'version') }}</p>
      </div>
      <button class="bare square" title="Close" @click="emit('close')"><X class="icon" /></button>
    </header>

    <template v-if="openVersion">
      <div class="version-header">
        <button class="bare back" @click="openVersion = null"><ChevronLeft class="icon small" />All versions</button>
        <p>
          <span class="meta">{{ formatRevision(openVersion.version) }}</span>
          {{ openVersion.version.author ?? 'Someone' }}
          <span class="quiet">· {{ formatDateTime(openVersion.version.createdAt) }}</span>
        </p>
      </div>
      <div class="scroll text"><DiffView :from="openVersion.previousText" :to="openVersion.text" /></div>
      <footer v-if="space.canWriteTo(path) && openVersion.version !== versions[0]">
        <button class="button accent" @click="restore(openVersion.text)">
          <RotateCcw class="icon small" />Restore
        </button>
      </footer>
    </template>

    <ol v-else class="scroll versions">
      <li v-for="(version, index) in versions" :key="version.version">
        <button @click="showVersion(index)">
          <span class="meta revision">{{ formatRevision(version) }}</span>
          <Avatar :name="version.author ?? 'Someone'" :picture="getPicture(version.authorId)" is-person :size="24" />
          <span class="grow">
            <span class="author">
              {{ version.author ?? 'Someone' }}
              <span v-if="version.tokenName" class="quiet">via {{ version.tokenName }}</span>
            </span>
            <span class="quiet details">
              {{ formatDateTime(version.createdAt) }}
              <template v-if="version.note"> · {{ version.note }}</template>
            </span>
          </span>
          <ChevronRight class="icon quiet" />
        </button>
      </li>
    </ol>
  </section>
</template>

<style scoped>
.panel {
  position: fixed;
  z-index: 5;
  inset: 0 0 0 auto;
  display: flex;
  flex-direction: column;
  width: min(40rem, 100vw);
  border-left: 1px solid rgb(var(--ink) / 0.09);
  background: var(--paper);
  box-shadow: -18px 0 48px -24px rgb(28 25 23 / 0.28);
  animation: slide-in 0.2s ease-out;
}

.panel.panel-leave-active { transition: transform 0.18s ease-in; }
.panel.panel-leave-to { transform: translateX(100%); }
.dark .panel { background: var(--raised); }

header {
  display: flex;
  align-items: start;
  padding: 1rem 0.75rem 0.75rem 1.25rem;
  border-bottom: 1px solid var(--line);
}

.title { font-size: 1.3rem; }
.scroll { flex: 1; overflow-y: auto; }

.versions button {
  display: flex;
  align-items: center;
  gap: 0.75rem;
  width: 100%;
  padding: 0.75rem 1.25rem;
  border-bottom: 1px solid var(--line);
}

.versions button:hover { background: rgb(var(--ink) / 0.03); }
.revision { width: 5rem; }
.author { display: block; font-size: 13.5px; line-height: 1.4; }
.details { font-size: 12px; }

.version-header {
  display: grid;
  justify-items: start;
  gap: 0.25rem;
  padding: 0.6rem 1.25rem 0.75rem;
}

.back { margin-left: -0.55rem; }
.text { padding: 0 1.25rem 1.25rem; }
footer { padding: 0.75rem 1.25rem; border-top: 1px solid var(--line); }
footer .button { width: 100%; padding: 0.5rem; }
</style>
