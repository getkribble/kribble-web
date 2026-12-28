<script setup lang="ts">
import { ArrowLeft, ChevronDown, ChevronsUpDown, ExternalLink, House, LibraryBig, Plus, Search, Settings, Users } from '@lucide/vue'
import { computed, inject, onMounted, ref } from 'vue'
import { getNameColour } from '../format'
import { goToMainBranch } from '../git/git-actions'
import { getPullRequestAddress } from '../git/git-state'
import { addPage } from '../page/page-actions'
import { router } from '../router'
import { openSearch } from '../search/open-search'
import { me, organisationName } from '../session'
import { addSpace } from '../space/add-space'
import { spaceKey } from '../space/space'
import { getSpaceMenu } from '../space/space-menu'
import { addTeam } from '../teams/add-team'
import TeamLogo from '../teams/TeamLogo.vue'
import { currentTeam, isOverviewLoaded, loadOverview, showTeam, spaces, teams } from '../teams/teams-and-spaces'
import { type MenuItem, openMenu, openWideMenu } from '../ui/open-menu'
import { getDropClass, onDragLeave, onDragOver, onDrop } from './dragging'
import TreeList from './TreeList.vue'
import UserMenuButton from './UserMenuButton.vue'

/** Null on the home page. */
const openSpace = inject(spaceKey, null)
/** Undefined on the main git branch. */
const otherBranch = computed(() => openSpace?.git.openBranches.value.find(({ branch }) => !branch.isMain))
const pullRequestAddress = computed(() => otherBranch.value && getPullRequestAddress(otherBranch.value))

const isSpaceListOpen = ref(true)
const isAdmin = computed(() => me.value?.user?.isAdmin ?? false)
/** While loading, the name isn't shown, because it would change right after. */
const isTeamKnown = computed(() => currentTeam.value !== undefined || isOverviewLoaded.value)

onMounted(loadOverview)

function openTeamMenu(event: MouseEvent) {
  const team = currentTeam.value
  const teamItems = teams.value.map(({ name, slug }) => ({
    label: name,
    isChosen: slug === team?.slug,
    action: () => changeTeam(slug),
  }))
  const otherItems: MenuItem[] = []
  if (team?.isMember) {
    otherItems.push({ label: 'Team settings', icon: Settings, action: () => router.push(`/teams/${team.slug}`) })
  }
  if (isAdmin.value) otherItems.push({ label: 'New team', icon: Users, action: addTeam })
  openWideMenu(event, [teamItems, otherItems])
}

async function changeTeam(slug: string) {
  await router.push('/')
  await showTeam(slug)
}

function isOpenSpace(slug: string) {
  return slug === openSpace?.mainSlug.value
}
</script>

<template>
  <aside class="side">
    <div class="top">
      <button
        class="head"
        :class="{ loading: !isTeamKnown }"
        :disabled="teams.length === 0 && !isAdmin"
        title="Team menu"
        aria-haspopup="menu"
        @click="openTeamMenu"
      >
        <TeamLogo :team="currentTeam" :size="36" />
        <span class="grow">
          <strong class="truncate">{{ currentTeam?.name ?? organisationName }}</strong>
          <span v-if="currentTeam" class="meta truncate">{{ organisationName }}</span>
        </span>
        <ChevronsUpDown class="icon small" />
      </button>
      <UserMenuButton class="narrow-only" />
    </div>
    <button class="search-button" @click="openSearch">
      <Search class="icon small" />
      <span class="grow">Search</span>
      <kbd>Ctrl K</kbd>
    </button>
    <RouterLink to="/" class="side-row home" exact-active-class="selected"><House class="icon" />Home</RouterLink>

    <nav class="scroll" aria-label="Spaces and pages">
      <div class="row">
        <button class="heading grow" :aria-expanded="isSpaceListOpen" @click="isSpaceListOpen = !isSpaceListOpen">
          Spaces<ChevronDown class="icon tiny" />
        </button>
        <button v-if="currentTeam?.isMember" class="bare square add" title="New space" @click="addSpace()"><Plus class="icon small" /></button>
      </div>
      <template v-if="isSpaceListOpen">
        <div v-for="space in spaces" :key="space.id">
          <!-- The drop target for the top folder. -->
          <div
            class="space"
            :class="isOpenSpace(space.slug) && getDropClass(openSpace!.tree.value)"
            @contextmenu="openMenu($event, getSpaceMenu(space, openSpace))"
            @dragover="isOpenSpace(space.slug) && onDragOver($event, openSpace!, openSpace!.tree.value)"
            @dragleave="onDragLeave"
            @drop="openSpace && onDrop($event, openSpace)"
          >
            <RouterLink :to="`/s/${space.slug}/`" class="side-row" exact-active-class="selected">
              <LibraryBig class="icon coloured" :style="{ color: getNameColour(space.name) }" />
              <span class="name-lines" :title="space.name">{{ space.name }}</span>
            </RouterLink>
            <button
              v-if="isOpenSpace(space.slug) && openSpace!.canWriteTo('')"
              class="bare square add"
              title="New page"
              @click="addPage(openSpace!, '')"
            >
              <Plus class="icon small" />
            </button>
          </div>
          <button
            v-if="isOpenSpace(space.slug) && otherBranch"
            class="side-row back"
            @click="goToMainBranch(openSpace!, otherBranch)"
          >
            <ArrowLeft class="icon small" />
            <span class="name-lines">Leave {{ otherBranch.branch.name }}</span>
          </button>
          <a
            v-if="isOpenSpace(space.slug) && pullRequestAddress"
            :href="pullRequestAddress"
            target="_blank"
            rel="noopener"
            class="side-row back"
          >
            <ExternalLink class="icon small" />
            <span class="truncate">Open a pull request</span>
          </a>
          <TreeList v-if="isOpenSpace(space.slug)" :entries="openSpace!.tree.value.children" />
        </div>
      </template>
    </nav>
  </aside>
</template>

<style scoped>
.side {
  display: flex;
  flex-direction: column;
  border-right: 1px solid var(--line);
  background: var(--side);
}

.top { display: flex; align-items: center; margin: 0.5rem 0.5rem 0.25rem; }
.narrow-only { display: none; }

.head {
  display: flex;
  flex: 1;
  align-items: center;
  gap: 0.625rem;
  min-width: 0;
  padding: 0.375rem 0.5rem;
  border-radius: 0.75rem;
  text-align: left;
}

.head:hover { background: var(--hover); }
.head.loading { visibility: hidden; }

.head strong {
  display: block;
  font-size: 15px;
  font-weight: 600;
  line-height: 1.2;
}

.head .meta { display: block; font-size: 12px; }

.search-button {
  display: flex;
  align-items: center;
  gap: 0.5rem;
  margin: 0.25rem 0.75rem 0.5rem;
  padding: 0.4rem 0.6rem;
  border-radius: 0.5rem;
  background: var(--hover);
  font-size: 13px;
  color: var(--text-quiet);
}

.search-button:hover { background: var(--chosen); }
.search-button kbd { border: 0; }
.home { margin: 0 0.5rem; width: auto; }

.scroll {
  flex: 1;
  overflow-y: auto;
  overscroll-behavior: contain;
  padding: 0.25rem 0.5rem 1rem;
}

.heading {
  display: flex;
  align-items: center;
  gap: 0.25rem;
  padding: 0.75rem 0.5rem 0.25rem;
  font-size: 12.5px;
  font-weight: 500;
  color: var(--text-faint);
}

.heading:hover { color: var(--text-soft); }
.heading .icon { opacity: 0; transition: rotate 0.15s; }
.heading:hover .icon, .heading[aria-expanded='false'] .icon { opacity: 0.8; }
.heading[aria-expanded='false'] .icon { rotate: -90deg; }
.row { gap: 0; }
.add.bare { width: 1.5rem; height: 1.5rem; }
.row .add { margin-top: 0.5rem; opacity: 0; }
.row:hover .add, .row .add:focus-visible { opacity: 1; }
.space { position: relative; }
.space:has(.add) .side-row { padding-right: 2.75rem; }
.space .side-row { font-weight: 500; color: var(--text); }
.space .add { position: absolute; right: 0.25rem; top: 0.2rem; }
.coloured { opacity: 1 !important; }
.dark .coloured { filter: brightness(1.7); }
.back { padding-left: 1.5rem; font-size: 13px; color: var(--accent-text); }

@media (hover: none) {
  .row .add { opacity: 1; }
}

@media (pointer: coarse) {
  .head strong { font-size: 18px; }
  .head .meta { font-size: 13px; }
  .search-button { min-height: 2.75rem; font-size: 16px; }
  .heading { font-size: 14px; }
  .add.bare { width: 2.75rem; height: 2.75rem; }
  .space .add { top: 0; }
}

@media (max-width: 820px) {
  .narrow-only { display: block; }
}
</style>

<!-- Not scoped, because TreeList uses it too. -->
<style>
.side-row {
  position: relative;
  display: flex;
  align-items: center;
  gap: 0.625rem;
  width: 100%;
  padding: 5px 0.5rem;
  border-radius: 0.5rem;
  font-size: 14px;
  line-height: 1.375;
  color: var(--text-soft);
}

.side-row:hover { background: rgb(var(--ink) / 0.04); }
.side-row > .icon { opacity: 0.55; }

@media (pointer: coarse) {
  .side-row { min-height: 2.75rem; gap: 0.75rem; font-size: 17px; }
}

.side-row.selected { background: var(--chosen); font-weight: 500; color: var(--text); }

/* The drop position. See dragging.ts. */
.drop-into {
  border-radius: 0.5rem;
  background: color-mix(in srgb, var(--accent) 14%, transparent) !important;
}

.drop-before { box-shadow: 0 -2px 0 var(--accent); }
.drop-after { box-shadow: 0 2px 0 var(--accent); }
.side-row.selected > .icon { color: var(--accent-text); opacity: 1; }
</style>
