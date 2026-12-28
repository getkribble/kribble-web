<script setup lang="ts">
// The path is empty without a picture. The slot then shows the default.
import { pickFile } from '../browser'
import { getUploadName } from '../editor/uploads'
import { useSpace } from '../space/space'
import { fitIntoSquare } from '../ui/square-picture'

const props = defineProps<{
  /** Such as "icon". */
  name: string
  /** Icons are scaled to a small square. */
  isIcon?: boolean
}>()
const path = defineModel<string>({ required: true })
const space = useSpace()

/** Formats that all browsers show. */
const PICTURE_TYPES = '.png,.jpg,.jpeg,.webp,.svg'

async function choosePicture() {
  const file = await pickFile(PICTURE_TYPES)
  if (!file) return

  const picture = props.isIcon ? await createIcon(file) : file
  const uploaded = await space.api.uploadFile(`_assets/${getUploadName(picture)}`, picture)
  path.value = uploaded.path
}

/** An SVG stays as it is, because it's sharp at any size. */
async function createIcon(file: File) {
  if (file.type === 'image/svg+xml') return file

  const icon = await fitIntoSquare(file)
  return new File([icon], file.name.replace(/\.\w+$/, '.png'), { type: icon.type })
}
</script>

<template>
  <div class="picture">
    <img v-if="path" :src="space.getFileAddress(path)" :alt="`The ${name}`" />
    <slot v-else />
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
