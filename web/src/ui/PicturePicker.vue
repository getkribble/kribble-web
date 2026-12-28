<script setup lang="ts">
// The slot shows the current picture.
import { useTemplateRef } from 'vue'
import { api, type PictureOwner } from '../api'
import { loadMe } from '../session'

const props = defineProps<{ owner: PictureOwner; picture?: string | null }>()
const fileInput = useTemplateRef<HTMLInputElement>('fileInput')

const PICTURE_SIZE = 256

async function upload() {
  const input = fileInput.value!
  const file = input.files?.[0]
  input.value = '' // allows choosing the same file again
  if (!file) return

  await api.setPicture(props.owner, await createThumbnail(file))
  await loadMe()
}

async function remove() {
  await api.deletePicture(props.owner)
  await loadMe()
}

/** Crops a picture to a small square, to avoid uploads of full-size photos. */
async function createThumbnail(file: File) {
  const image = await readImage(file)
  const side = Math.min(image.width, image.height)
  const left = (image.width - side) / 2
  const top = (image.height - side) / 2

  const canvas = new OffscreenCanvas(PICTURE_SIZE, PICTURE_SIZE)
  const context = canvas.getContext('2d')!
  context.imageSmoothingQuality = 'high'
  context.drawImage(image, left, top, side, side, 0, 0, PICTURE_SIZE, PICTURE_SIZE)
  return canvas.convertToBlob({ type: 'image/png' }) // PNG, because a logo can be transparent
}

async function readImage(file: File) {
  try {
    return await createImageBitmap(file)
  } catch {
    throw new Error('This picture format isn’t supported.')
  }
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
