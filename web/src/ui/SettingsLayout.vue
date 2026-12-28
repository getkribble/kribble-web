<script setup lang="ts">
// The hash has the open section: /account#tokens.
import { ArrowLeft } from '@lucide/vue'
import { computed } from 'vue'
import { useRoute } from 'vue-router'
import Avatar from './Avatar.vue'

export interface SettingsSection {
  id: string
  name: string
  description: string
}

const props = defineProps<{
  /** The name of the person, team or space. */
  owner: string
  isPerson?: boolean
  picture?: string | null
  backAddress: string
  sections: SettingsSection[]
}>()

const route = useRoute()
const openSection = computed(() => {
  const section = props.sections.find(({ id }) => `#${id}` === route.hash)
  return section ?? props.sections[0]!
})
</script>

<template>
  <div class="settings">
    <aside>
      <RouterLink :to="backAddress" class="bare back"><ArrowLeft class="icon small" />Back</RouterLink>
      <div class="owner">
        <Avatar
          :name="owner"
          :is-person="isPerson"
          :picture="picture"
          :size="36"
          :colour="isPerson ? 'var(--accent)' : undefined"
        />
        <span class="grow">
          <strong class="truncate">{{ owner }}</strong>
          <span class="meta">Settings</span>
        </span>
      </div>
      <nav>
        <RouterLink
          v-for="section in sections"
          :key="section.id"
          :to="{ hash: `#${section.id}` }"
          replace
          class="section"
          :class="{ selected: section.id === openSection.id }"
        >
          {{ section.name }}
        </RouterLink>
      </nav>
    </aside>
    <main>
      <h1 class="title">{{ openSection.name }}</h1>
      <p class="quiet description">{{ openSection.description }}</p>
      <div class="stack"><slot :section="openSection.id" /></div>
    </main>
  </div>
</template>

<style scoped>
.settings { display: flex; min-height: 100dvh; }

aside {
  position: sticky;
  top: 0;
  flex: none;
  width: 260px;
  height: 100dvh;
  padding: 0.5rem;
  border-right: 1px solid var(--line);
  background: var(--side);
}

.back { margin: 0.25rem; }

.owner {
  display: flex;
  align-items: center;
  gap: 0.625rem;
  padding: 1.25rem 0.75rem 1rem;
}

.owner strong { display: block; font-weight: 600; line-height: 1.3; }
.owner .meta { display: block; }

.section {
  display: block;
  margin-bottom: 1px;
  padding: 0.4rem 0.75rem;
  border-radius: 0.5rem;
  font-size: 13px;
  color: var(--text-soft);
}

.section:hover { background: var(--hover); color: var(--text); }

.section.selected {
  background: var(--paper);
  font-weight: 500;
  color: var(--text);
  box-shadow: 0 1px 2px rgb(28 25 23 / 0.08), 0 0 0 1px rgb(28 25 23 / 0.05);
}

.dark .section.selected { background: rgb(255 255 255 / 0.09); box-shadow: none; }

main {
  flex: 1;
  min-width: 0;
  max-width: 50rem;
  margin: 0 auto;
  padding: 3.5rem 2rem 4rem;
}

.title { margin-bottom: 0.4rem; font-size: 2.1rem; }
.description { margin-bottom: 2rem; }

@media (max-width: 820px) {
  .settings { display: block; }

  aside {
    position: static;
    width: auto;
    height: auto;
    border-right: 0;
    border-bottom: 1px solid var(--line);
  }

  nav { display: flex; flex-wrap: wrap; gap: 0.25rem; }
  .section { margin: 0; padding-block: 0.6rem; }
  .owner { padding-block: 0.5rem; }
  main { padding: 1.5rem 1rem 3rem; }
}
</style>
