<script setup lang="ts">
import { useData, useRoute, withBase } from 'vitepress'
import DefaultTheme from 'vitepress/theme'
import { computed, nextTick, onMounted, ref, watch } from 'vue'
import { BEHAVIOURS } from '@kribble/blocks/page-ui'
import { addBlockBehaviour, type BlockBehaviour, copyText, showBlocks, showHeadingInAddress } from '@kribble/engine/page-ui'

const { frontmatter, lang, theme } = useData()
const route = useRoute()

const updated = computed(() => {
  const date: string | undefined = frontmatter.value.updated
  if (!date) return ''
  const format = new Intl.DateTimeFormat(lang.value, { dateStyle: 'medium', timeZone: 'UTC' })
  return format.format(new Date(date))
})

// ---- the page as markdown ----

const isCopied = ref(false)
watch(() => route.path, () => (isCopied.value = false))

async function copyPage() {
  const response = await fetch(withBase(frontmatter.value.markdown))
  await copyText(await response.text())
  isCopied.value = true
}

// ---- sections ----

/** The entries of the top menu that are folders of the site. */
const sections = computed(() => {
  const entries: { text: string; link: string; activeMatch?: string }[] = theme.value.nav ?? []
  return entries.filter((entry) => entry.activeMatch)
})

function isOpen(activeMatch: string) {
  const path = '/' + route.path.slice(withBase('/').length)
  return new RegExp(activeMatch).test(path)
}

// ---- blocks, and links to headings ----

function showPage() {
  showBlocks(document)
  showHeadingInAddress()
}

onMounted(() => {
  addBlockBehaviour(...BEHAVIOURS)
  showPage()
  addEventListener('hashchange', showHeadingInAddress)
  void loadAddedBehaviours()
})

/** Added blocks have a file with their behaviour. */
async function loadAddedBehaviours() {
  const addresses: string[] = theme.value.blockBehaviours
  if (addresses.length === 0) return
  const modules = await Promise.all(addresses.map((address) => import(/* @vite-ignore */ address)))
  addBlockBehaviour(...modules.map((module: { default: BlockBehaviour }) => module.default))
  showPage()
}

watch(() => route.path, () => nextTick(showPage))
</script>

<template>
  <DefaultTheme.Layout>
    <template #doc-before>
      <p v-if="frontmatter.markdown" class="page-facts">
        <span v-if="frontmatter.trail" class="trail">{{ frontmatter.trail.join(' / ') }}</span>
        <time v-if="updated" :datetime="frontmatter.updated" title="Last changed">{{ updated }}</time>
        <button type="button" title="Copy the page as markdown" @click="copyPage">
          {{ isCopied ? 'Copied' : 'Copy page' }}
        </button>
      </p>
    </template>

    <template #sidebar-nav-before>
      <ul v-if="sections.length > 0" class="sections">
        <li v-for="section in sections" :key="section.link">
          <!-- The engine escapes the texts of menus. VitePress renders them as HTML too. -->
          <a :href="withBase(section.link)" :class="{ 'is-open': isOpen(section.activeMatch!) }" v-html="section.text" />
        </li>
      </ul>
    </template>

    <template #page-bottom>
      <p v-if="frontmatter.isLanding && theme.siteFooter" class="site-footer">{{ theme.siteFooter }}</p>
    </template>

    <template #doc-after>
      <p v-if="theme.siteFooter" class="site-footer">{{ theme.siteFooter }}</p>
    </template>
  </DefaultTheme.Layout>
</template>

<style scoped>
.page-facts {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 0.25rem 1.5rem;
  margin-bottom: 1.75rem;
  padding-bottom: 0.75rem;
  border-bottom: 1px solid var(--vp-c-divider);
  font-size: 0.8rem;
  line-height: 1.6;
  color: var(--vp-c-text-3);
}
.page-facts button { margin-left: auto; font-weight: 500; }
.page-facts button:hover { color: var(--vp-c-text-1); }

.sections { margin-bottom: 0.75rem; padding: 0.75rem 0; border-bottom: 1px solid var(--vp-c-divider); }
.sections a { display: block; padding: 0.3rem 0; font-size: 0.875rem; font-weight: 500; color: var(--vp-c-text-2); }
.sections a.is-open { color: var(--vp-c-brand-1); }

.site-footer { margin-top: 3rem; padding-top: 1.5rem; border-top: 1px solid var(--vp-c-divider); font-size: 0.8rem; white-space: pre-line; color: var(--vp-c-text-3); }

@media (min-width: 960px) {
  .sections { display: none; }
}
</style>
