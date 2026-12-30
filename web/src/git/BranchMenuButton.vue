<script setup lang="ts">
// Empty for a page or folder that is only in Kribble.
import { computed } from 'vue'
import { useSpace } from '../space/space'
import { openMenu } from '../ui/open-menu'
import { getBranchItems } from './git-actions'

const props = defineProps<{ path: string }>()
const space = useSpace()

const openBranch = computed(() => space.git.findOpenBranch(props.path))
</script>

<template>
  <span v-if="openBranch">
    <i>Branch </i>
    <button title="More for this branch" aria-haspopup="menu" @click="openMenu($event, [{ items: getBranchItems(space, openBranch) }])">
      {{ openBranch.branch.name }}
    </button>
    <slot />
  </span>
</template>

<style scoped>
button { font: inherit; text-transform: none; } /* branch names are case-sensitive */
button:hover { color: var(--accent-text); }
</style>
