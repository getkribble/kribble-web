<script setup lang="ts">
import type { SiteSettings } from '../api'
import Select from '../ui/Select.vue'
import SitePicture from './SitePicture.vue'
import { DEFAULT_LOOK, type SiteLook } from './sites'

const look = defineModel<SiteLook>({ required: true })

const COLOURS = [
  { setting: 'colour', name: 'Links and buttons' },
  { setting: 'background', name: 'Light background' },
  { setting: 'darkBackground', name: 'Dark background' },
] as const satisfies { setting: keyof SiteSettings; name: string }[]

const FONT_CHOICES = [
  { value: '', label: 'Serif' },
  { value: 'sans', label: 'Same as text' },
]

function resetColours() {
  for (const { setting } of COLOURS) look.value[setting] = DEFAULT_LOOK[setting]
}
</script>

<template>
  <div class="part">
    <h2>Appearance</h2>
    <div class="stack">
      <SitePicture v-model="look.logo" name="logo" hint="Default: the organisation’s picture" />

      <div class="colours">
        <label v-for="{ setting, name } in COLOURS" :key="setting" class="field">
          {{ name }} <input v-model="look[setting]" class="colour" type="color" />
        </label>
        <button type="button" class="bare" @click="resetColours">Reset colours</button>
      </div>

      <label class="field">
        Headings
        <Select v-model="look.headingFont" :choices="FONT_CHOICES" />
      </label>
      <label class="field">
        Social links
        <textarea v-model="look.socialLinks" class="input" rows="2" placeholder="https://github.com/…" />
        <small>One URL per line. Shown as icons at the top right.</small>
      </label>
      <label class="field">
        Footer
        <textarea v-model="look.footer" class="input" rows="2" placeholder="© Our company" />
      </label>
    </div>
  </div>
</template>

<style scoped>
.part { border-top: 1px solid var(--line); }
.stack { margin-top: 0.9rem; }
.colours { display: flex; flex-wrap: wrap; align-items: flex-end; gap: 0.75rem 1.5rem; }
textarea { display: block; resize: vertical; }

.colour {
  display: block;
  width: 3.5rem;
  height: 2rem;
  margin-top: 0.375rem;
  padding: 0;
  border: 0;
  background: none;
  cursor: pointer;
}
</style>
