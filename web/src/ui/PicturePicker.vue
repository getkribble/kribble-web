<script setup lang="ts">
// The slot shows the current picture.
import { useTemplateRef } from 'vue'
import { api, type PictureOwner } from '../api'
import { cropToSquare, fitIntoSquare } from './square-picture'

const props = defineProps<{ owner: PictureOwner; picture?: string | null }>()
const emit = defineEmits<{ changed: [] }>()
const fileInput = useTemplateRef<HTMLInputElement>('fileInput')

async function upload() {
  const input = fileInput.value!
  const file = input.files?.[0]
  input.value = '' // allows choosing the same file again
  if (!file) return

  const picture = props.owner === 'me' ? await cropToSquare(file) : await fitIntoSquare(file)
  await api.setPicture(props.owner, picture)
  emit('changed')
}

async function remove() {
  await api.deletePicture(props.owner)
  emit('changed')
}
</script>

<template>
  <div class="picker">
    <slot />
    <button type="button" class="button" @click="fileInput?.click()">
      {{ picture ? 'Change picture' : 'Add picture' }}
    </button>
    <button v-if="picture" type="button" class="bare" @click="remove">Remove</button>
    <input ref="fileInput" type="file" accept="image/*" hidden aria-label="Picture" @change="upload" />
  </div>
</template>

<style scoped>
.picker { display: flex; flex-wrap: wrap; align-items: center; gap: 0.5rem; }
</style>
