<script setup lang="ts">
import { nextTick, onBeforeUnmount, onMounted, useTemplateRef, watch } from 'vue'
import {
  addFullScreenButtons,
  findClickedPicture,
  handleBlockClick,
  handleCopyClick,
  isFullScreenButton,
  openFullScreen,
  revealElement,
  showBlocks,
} from '../page-ui'
import { router } from '../router'
import { vPageHtml } from './page-html'

const props = defineProps<{
  html: string
  /** The prefix of links to other pages. */
  pagesAddress: string
  /** A double click opens the editor, so one click on a picture does nothing. */
  canEdit: boolean
}>()
const root = useTemplateRef<HTMLElement>('root')

onMounted(() => {
  addFullScreenButtons(root.value!)
  showBlocks(root.value!)
  showHeadingInAddress()
  addEventListener('hashchange', showHeadingInAddress)
})
onBeforeUnmount(() => removeEventListener('hashchange', showHeadingInAddress))

watch(() => props.html, async () => {
  await nextTick()
  if (!root.value) return
  addFullScreenButtons(root.value)
  showBlocks(root.value)
})

function onClick(event: MouseEvent) {
  if (handleBlockClick(event, root.value!)) return

  const picture = findClickedPicture(event)
  if (picture && (isFullScreenButton(event.target) || !props.canEdit)) openFullScreen(picture)
  void handleCopyClick(event)

  const address = (event.target as Element).closest('a')?.getAttribute('href')
  const opensElsewhere = event.ctrlKey || event.metaKey || event.shiftKey // in a new tab or window
  if (address?.startsWith(props.pagesAddress) && !opensElsewhere) {
    event.preventDefault()
    void router.push(address)
  }
}

/** Also opens the blocks around the heading. */
function showHeadingInAddress() {
  const id = decodeURIComponent(location.hash.slice(1))
  if (!id) return
  const heading = root.value?.querySelector<HTMLElement>(`#${CSS.escape(id)}`)
  if (!heading) return

  revealElement(root.value!, heading)
  heading.scrollIntoView()
}

defineExpose({ showHeadingInAddress })
</script>

<template>
  <div ref="root" class="page" v-page-html="html" @click="onClick" />
</template>
