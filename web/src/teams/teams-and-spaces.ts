import { computed, ref, shallowRef } from 'vue'
import { api, type Overview, type Space, type Team } from '../api'

const STORAGE_KEY = 'team'

/** The teams that the user is in, or sees single spaces of. */
export const teams = shallowRef<Team[]>([])
const currentTeamSlug = ref(localStorage.getItem(STORAGE_KEY) ?? '')
/** Undefined for a user without a team. */
export const currentTeam = computed(() => teams.value.find((team) => team.slug === currentTeamSlug.value))

const spacesOfAllTeams = shallowRef<Space[]>([])
export const spaces = computed(() => spacesOfAllTeams.value.filter((space) => space.team === currentTeamSlug.value))

const EMPTY_OVERVIEW: Overview = { spaces: [], changes: [] }
export const overview = shallowRef(EMPTY_OVERVIEW)
export const isOverviewLoaded = ref(false)

let runningLoad: Promise<void> | null = null

/** The sidebar and the home page call this at the same time, and share one request. */
export function loadOverview() {
  runningLoad ??= requestOverview().finally(() => (runningLoad = null))
  return runningLoad
}

async function requestOverview() {
  let requestedTeam = currentTeamSlug.value
  const [newTeams, newSpaces, firstOverview] = await Promise.all([
    api.getTeams(),
    api.getSpaces(),
    api.getOverview(requestedTeam),
  ])
  let newOverview = firstOverview
  teams.value = newTeams
  spacesOfAllTeams.value = newSpaces
  if (!currentTeam.value) setCurrentTeam((newTeams.find((team) => !team.isPersonal) ?? newTeams[0])?.slug ?? '')

  // On the first visit, or when the team changed meanwhile.
  while (requestedTeam !== currentTeamSlug.value) {
    requestedTeam = currentTeamSlug.value
    newOverview = await api.getOverview(requestedTeam)
  }
  overview.value = newOverview
  isOverviewLoaded.value = true
}

/** Remembers the team in this browser. */
export async function showTeam(slug: string) {
  if (slug === currentTeamSlug.value) return
  setCurrentTeam(slug)
  await loadOverview()
}

export async function showPersonalTeam() {
  const { slug } = await api.getOrAddPersonalTeam()
  await showTeam(slug)
}

function setCurrentTeam(slug: string) {
  currentTeamSlug.value = slug
  localStorage.setItem(STORAGE_KEY, slug)
  overview.value = EMPTY_OVERVIEW
  isOverviewLoaded.value = false
}

export function getPageCount(slug: string) {
  return overview.value.spaces.find((space) => space.space === slug)?.pages ?? 0
}

export function getSpaceName(slug: string) {
  return spaces.value.find((space) => space.slug === slug)?.name ?? slug
}
