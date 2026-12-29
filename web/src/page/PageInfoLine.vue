<script setup lang="ts">
import { computed, shallowRef, watch } from 'vue'
import type { Version } from '../api'
import { formatTimeAgo } from '../format'
import BranchMenuButton from '../git/BranchMenuButton.vue'
import { useSpace } from '../space/space'
import ReadingTime from './ReadingTime.vue'
import { isNewPage } from './unsaved-drafts'

const props = defineProps<{ path: string; text: string; version: number }>()
const emit = defineEmits<{
  openGitConflict: []
}>()
const space = useSpace()

const lastVersion = shallowRef<Version>()
const authorName = computed(() => {
  const author = lastVersion.value?.author ?? 'someone'
  const tokenName = lastVersion.value?.tokenName
  return tokenName ? `${author} via ${tokenName}` : author
})

/** The git host's reason why the page isn't in git yet. */
const gitError = computed(() => space.git.findOpenBranch(props.path)?.branch.error)
const hasConflict = computed(() => space.git.conflictingPaths.value.has(props.path))
const isWaiting = computed(() => space.git.waitingPaths.value.has(props.path))

async function loadLastVersion() {
  if (isNewPage(props.path)) return
  try {
    const versions = await space.api.getVersions(props.path)
    lastVersion.value = versions[0]
  } catch {
    lastVersion.value = undefined // not needed to show the page
  }
}
watch(() => props.path, loadLastVersion, { immediate: true })
space.listenToEvents({
  onConnect() {},
  onNoteChanged(change) {
    if (change.path === props.path) void loadLastVersion()
  },
})
</script>

<template>
  <p class="meta facts">
    <span v-if="!isNewPage(path)"><i>Version</i> {{ lastVersion?.version ?? version }}</span>
    <span v-if="lastVersion">
      <i>Saved</i> {{ formatTimeAgo(lastVersion.createdAt) }} <i>by</i> {{ authorName }}
    </span>
    <BranchMenuButton :path="path">
      <template v-if="hasConflict">
        · <button class="problem" @click="emit('openGitConflict')">conflict with git</button>
      </template>
      <template v-else-if="isWaiting">
        · <span class="problem" :title="gitError">not in git yet</span>
      </template>
    </BranchMenuButton>
    <ReadingTime :text="text" />
  </p>
</template>

<style scoped>
.problem { font: inherit; text-transform: inherit; color: var(--danger); }
</style>
