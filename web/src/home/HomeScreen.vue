<script setup lang="ts">
import { Bot, Plus } from '@lucide/vue'
import { computed, onMounted, ref } from 'vue'
import { formatCount, formatTimeAgo } from '../format'
import AppLayout from '../layout/AppLayout.vue'
import { getPageAddress } from '../paths'
import { getPicture, me } from '../session'
import { addSpace } from '../space/add-space'
import {
  currentTeam,
  getPageCount,
  getSpaceName,
  isOverviewLoaded,
  loadOverview,
  overview,
  spaces,
} from '../teams/teams-and-spaces'
import Avatar from '../ui/Avatar.vue'
import { type ChangeGroup, countSavesPerDay, getWeekTotals, groupChangesByDay } from './changes-by-day'

const DAYS_PER_STEP = 4
const MAX_PAGES_PER_GROUP = 6
/** The least accent colour of a day with saves, in percent. */
const MIN_HEAT = 25

onMounted(loadOverview)

const greeting = computed(() => {
  const firstName = me.value?.user?.name.split(' ')[0]
  return `Good ${getPartOfDay(new Date().getHours())}, ${firstName}`
})

function getPartOfDay(hour: number) {
  if (hour < 5) return 'evening'
  if (hour < 12) return 'morning'
  if (hour < 18) return 'afternoon'
  return 'evening'
}

// ---- activity ----

const days = computed(() => groupChangesByDay(overview.value.changes))
const visibleDayCount = ref(DAYS_PER_STEP)

function isByUser(group: ChangeGroup) {
  return group.authorId === me.value?.user?.userId
}

function getVerb(group: ChangeGroup) {
  return group.pages.every((page) => page.isNew) ? 'wrote' : 'edited'
}

/** "Docs · 5m ago · 3 saves" */
function getDetails(group: ChangeGroup) {
  const details = [getSpaceName(group.space), formatTimeAgo(group.time)]
  const saves = group.pages[0]!.saves
  if (group.pages.length === 1 && saves > 1) details.push(`${saves} saves`)
  return details.join(' · ')
}

// ---- numbers ----

const weekTotals = computed(() => getWeekTotals(overview.value.changes))
/** "12 pages changed, 3 of 21 saves by agents" */
const weekSummary = computed(() => {
  const { pages, saves, savesByAgents } = weekTotals.value
  const changedPages = `${formatCount(pages, 'page')} changed`
  return savesByAgents > 0 ? `${changedPages}, ${savesByAgents} of ${formatCount(saves, 'save')} by agents` : changedPages
})

const savesPerDay = computed(() => countSavesPerDay(overview.value.changes))

/** The heat map colour. A day without saves keeps the grey of the styles. */
function getHeatStyle(saves: number) {
  if (saves === 0) return undefined
  const maxSaves = Math.max(...savesPerDay.value)
  const heat = MIN_HEAT + Math.round((saves / maxSaves) * (100 - MIN_HEAT))
  return { background: `color-mix(in oklab, var(--accent) ${heat}%, transparent)` }
}
</script>

<template>
  <AppLayout :crumbs="[{ text: 'Home' }]">
    <div class="home">
      <h1 class="title">{{ greeting }}</h1>

      <section class="spaces">
        <div class="row">
          <h2 class="label grow">Spaces</h2>
          <button v-if="currentTeam?.isMember" class="bare new-space" @click="addSpace()">
            <Plus class="icon small" />New space
          </button>
        </div>
        <p v-if="isOverviewLoaded && spaces.length === 0" class="quiet">
          {{ currentTeam ? 'No spaces yet.' : 'You are not in a team yet. Ask a team owner to add you.' }}
        </p>
        <ul>
          <li v-for="space in spaces" :key="space.id">
            <RouterLink :to="`/s/${space.slug}/`" class="space">
              <Avatar :name="space.name" :size="32" />
              <span class="grow">
                <strong class="name-lines">{{ space.name }}</strong>
                <span class="meta">{{ formatCount(getPageCount(space.slug), 'page') }}</span>
              </span>
            </RouterLink>
          </li>
        </ul>
      </section>

      <div v-if="spaces.length > 0" class="columns">
        <section>
          <h2 class="label">Activity</h2>
          <p v-if="isOverviewLoaded && days.length === 0" class="quiet">No changes in the last month.</p>
          <div v-for="day in days.slice(0, visibleDayCount)" :key="day.name" class="day">
            <h3>{{ day.name }}</h3>
            <ol>
              <li v-for="(group, i) in day.groups" :key="i" class="change-group">
                <span class="author">
                  <Avatar
                    :name="group.author"
                    :picture="getPicture(group.authorId)"
                    is-person
                    :size="27"
                    :colour="isByUser(group) ? 'var(--accent)' : undefined"
                  />
                  <span v-if="group.tokenName" class="agent"><Bot class="icon tiny" /></span>
                </span>
                <div class="grow">
                  <p>
                    <strong>{{ isByUser(group) ? 'You' : group.author }}</strong>
                    <span v-if="group.tokenName" class="via">via {{ group.tokenName }}</span>
                    {{ getVerb(group) }}
                    <RouterLink
                      v-if="group.pages.length === 1"
                      class="page-link"
                      :to="getPageAddress(group.space, group.pages[0]!.path)"
                    >{{ group.pages[0]!.title }}</RouterLink>
                    <template v-else>{{ group.pages.length }} pages</template>
                  </p>
                  <p class="meta truncate">{{ getDetails(group) }}</p>
                  <ul v-if="group.pages.length > 1" class="page-list">
                    <li v-for="page in group.pages.slice(0, MAX_PAGES_PER_GROUP)" :key="page.path">
                      <RouterLink :to="getPageAddress(group.space, page.path)">
                        <span class="truncate">{{ page.title }}</span>
                        <span v-if="page.isNew" class="meta new">new</span>
                      </RouterLink>
                    </li>
                    <li v-if="group.pages.length > MAX_PAGES_PER_GROUP" class="quiet and-more">
                      and {{ group.pages.length - MAX_PAGES_PER_GROUP }} more
                    </li>
                  </ul>
                </div>
              </li>
            </ol>
          </div>
          <button v-if="days.length > visibleDayCount" class="bare" @click="visibleDayCount += DAYS_PER_STEP">
            Show older
          </button>
        </section>

        <aside v-if="days.length > 0">
          <h2 class="label">Last four weeks</h2>
          <div class="heat" role="img" :aria-label="`Saves per day: ${savesPerDay.join(', ')}`">
            <span
              v-for="(saves, i) in savesPerDay"
              :key="i"
              :style="getHeatStyle(saves)"
              :title="formatCount(saves, 'save')"
            />
          </div>
          <p class="meta">This week: {{ weekSummary }}</p>
        </aside>
      </div>
    </div>
  </AppLayout>
</template>

<style scoped>
.home { max-width: 64rem; margin: 0 auto; padding: 2.5rem 3rem 4rem; }
.title { margin-bottom: 2rem; font-size: 2.4rem; }
.columns { display: grid; grid-template-columns: minmax(0, 1fr) 15rem; gap: 2.5rem 3rem; }
aside .meta { margin-top: 0.75rem; }

.day { margin-bottom: 1.25rem; }

.day h3 {
  margin-bottom: 0.5rem;
  font-size: 12.5px;
  font-weight: 600;
  color: var(--text-soft);
}

.change-group {
  position: relative;
  display: flex;
  gap: 0.75rem;
  padding: 0.55rem 0;
  font-size: 13.5px;
  line-height: 1.5rem;
  overflow-wrap: anywhere;
  color: var(--text-soft);
}

.change-group:not(:last-child)::before {
  content: '';
  position: absolute;
  left: 13px;
  top: 2.4rem;
  bottom: -0.4rem;
  border-left: 1px solid var(--line);
}

.change-group strong { font-weight: 600; color: var(--text); }
.author { position: relative; align-self: start; line-height: 0; }

.agent {
  position: absolute;
  right: -4px;
  bottom: -3px;
  display: grid;
  place-items: center;
  width: 15px;
  height: 15px;
  border-radius: 50%;
  background: #8b5cf6;
  color: #fff;
  box-shadow: 0 0 0 2px var(--paper);
}

.via {
  padding: 0.05rem 0.35rem;
  border-radius: 0.3rem;
  background: var(--hover);
  font: 10.5px var(--mono);
  color: var(--text-quiet);
}

.page-link {
  font-weight: 500;
  color: var(--text);
  text-decoration: underline;
  text-decoration-color: color-mix(in oklab, var(--accent) 45%, transparent);
  text-underline-offset: 3px;
}

.page-link:hover { text-decoration-color: var(--accent); }

.page-list {
  margin: 0.4rem 0 0.25rem;
  padding-left: 0.5rem;
  border-left: 1px solid rgb(var(--ink) / 0.1);
  font-size: 13px;
  line-height: 1.4;
}

.page-list a {
  display: flex;
  align-items: baseline;
  gap: 0.6rem;
  padding: 0.25rem 0.5rem;
  border-radius: 0.4rem;
  color: var(--text);
}

.page-list a:hover { background: var(--hover); }
.new { margin-left: auto; color: var(--good); }
.and-more { padding: 0.25rem 0.5rem; }

.heat { display: grid; grid-template-columns: repeat(7, 1fr); gap: 0.25rem; }
.heat span { aspect-ratio: 1; border-radius: 3px; background: rgb(var(--ink) / 0.05); }
.new-space { margin: -0.75rem -0.5rem 0 0; }

.spaces { margin-bottom: 3rem; }
.spaces ul { display: grid; grid-template-columns: repeat(auto-fill, minmax(17rem, 1fr)); gap: 0.25rem 1.5rem; }

.space {
  display: flex;
  align-items: center;
  gap: 0.75rem;
  margin: 0 -0.5rem;
  padding: 0.5rem;
  border-radius: 0.5rem;
}

.space:hover { background: var(--hover); }
.space strong { font-weight: 500; line-height: 1.35; }
.space .meta { display: block; line-height: 1.4; }

@media (max-width: 1000px) {
  .home { padding: 2rem 1rem 3rem; }
  .columns { grid-template-columns: minmax(0, 1fr); }
}
</style>
