<script setup lang="ts">
import { ExternalLink } from '@lucide/vue'
import type { Site } from '../api'
import { describeSiteStatus, isBuilding } from './sites'

defineProps<{ site: Site }>()

/** "https://docs.example.com/ · at Production · from guides" */
function describeSitePlace(site: Site) {
  const parts = [site.address || site.slug]
  if (site.target) parts.push(`at ${site.target}`)
  if (site.folder) parts.push(`from ${site.folder}`)
  return parts.join(' · ')
}
</script>

<template>
  <span class="grow">
    <a v-if="site.build > 0 && site.address" :href="site.address" target="_blank" rel="noopener" class="address">
      <strong>{{ site.settings.title }}</strong><ExternalLink class="icon tiny" />
    </a>
    <strong v-else>{{ site.settings.title }}</strong>
    <span class="meta place">{{ describeSitePlace(site) }}</span>
    <span class="status" :class="{ busy: isBuilding(site), failed: site.status === 'failed' }" role="status">
      <span v-if="isBuilding(site)" class="spinner" />{{ describeSiteStatus(site) }}
    </span>
  </span>
</template>

<style scoped>
.address { display: inline-flex; align-items: center; gap: 0.35rem; }
.address:hover { color: var(--accent-text); }

.place { display: block; overflow-wrap: anywhere; }

.status {
  display: flex;
  align-items: center;
  gap: 0.45rem;
  margin-top: 0.15rem;
  font-size: 12.5px;
  color: var(--text-quiet);
}

.status.busy { color: var(--accent-text); }
.status.failed { color: var(--danger); }

.spinner {
  flex: none;
  width: 0.8rem;
  height: 0.8rem;
  border: 2px solid color-mix(in srgb, currentColor 25%, transparent);
  border-top-color: currentColor;
  border-radius: 50%;
  animation: turn 0.8s linear infinite;
}

@keyframes turn {
  to { rotate: 1turn; }
}
</style>
