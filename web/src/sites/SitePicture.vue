<script setup lang="ts">
// The path is empty without a picture.
import { pickFile } from '../browser'
import { getUploadName } from '../editor/uploads'
import { useSpace } from '../space/space'

defineProps<{
  /** Such as "logo". */
  name: string
  /** What shows without a picture. */
  hint?: string
}>()
const path = defineModel<string>({ required: true })
const space = useSpace()

/** Formats that all browsers show. */
const PICTURE_TYPES = '.png,.jpg,.jpeg,.webp,.svg'

async function choosePicture() {
  const file = await pickFile(PICTURE_TYPES)
  if (!file) return

  const uploaded = await space.api.uploadFile(`_assets/${getUploadName(file)}`, file)
  path.value = uploaded.path
}
</script>

<template>
  <div class="picture">
    <img v-if="path" :src="space.getFileAddress(path)" :alt="`The ${name}`" />
    <span v-else-if="hint" class="quiet">{{ hint }}</span>
    <button type="button" class="button" @click="choosePicture">
      {{ path ? `Change ${name}` : `Choose ${name}` }}
    </button>
    <button v-if="path" type="button" class="bare" @click="path = ''">Remove</button>
  </div>
</template>

<style scoped>
.picture { display: flex; flex-wrap: wrap; align-items: center; gap: 0.5rem 0.75rem; }
.picture img { max-width: 8rem; height: 2.5rem; object-fit: contain; }
</style>
