<script setup lang="ts">
// Without a picture, and for spaces, it shows the first letter of the name on a colour.
import { computed } from 'vue'
import { getNameColour } from '../format'

const { name, size = 28, colour, picture } = defineProps<{
  name: string
  size?: number
  /** Replaces the colour of the name. */
  colour?: string
  /** People are round, everything else is square. */
  isPerson?: boolean
  /** The hash of the picture. */
  picture?: string | null
}>()

const firstLetter = computed(() => [...name][0]?.toUpperCase() ?? '?')
</script>

<template>
  <img
    v-if="picture"
    class="avatar"
    :class="{ person: isPerson }"
    :style="{ '--size': `${size}px` }"
    :src="`/api/pictures/${picture}`"
    alt=""
  />
  <span
    v-else
    class="avatar"
    :class="{ person: isPerson }"
    :style="{ '--size': `${size}px`, background: colour ?? getNameColour(name) }"
    aria-hidden="true"
  >{{ firstLetter }}</span>
</template>

<style scoped>
.avatar {
  display: inline-grid;
  flex: none;
  place-items: center;
  width: var(--size);
  height: var(--size);
  border-radius: 28%;
  font: 600 calc(var(--size) * 0.5) / 1 var(--display);
  color: #fff;
  box-shadow: inset 0 1px 0 rgb(255 255 255 / 0.22), inset 0 -1px 0 rgb(0 0 0 / 0.1);
}

.avatar.person { border-radius: 50%; font: 700 calc(var(--size) * 0.43) / 1 var(--sans); box-shadow: none; }
img.avatar { object-fit: cover; box-shadow: none; }
</style>
