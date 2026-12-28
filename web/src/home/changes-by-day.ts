import type { RecentChange } from '../api'

export interface ChangedPage {
  path: string
  title: string
  saves: number
  isNew: boolean
}

export interface ChangeGroup {
  authorId: string | null
  author: string
  /** The access token, for agents and scripts. */
  tokenName: string | null
  space: string
  /** The time of the last change. */
  time: string
  pages: ChangedPage[]
}

export interface ActivityDay {
  name: string
  groups: ChangeGroup[]
}

const DAY_MS = 86_400_000
const DAYS_IN_WEEK = 7
const DAYS_SHOWN = 28

/** `changes` start with the newest. */
export function groupChangesByDay(changes: RecentChange[], now = new Date()) {
  const days: ActivityDay[] = []

  for (const change of changes) {
    const name = getDayName(change.createdAt, now)
    let day = days.at(-1)
    if (day?.name !== name) {
      day = { name, groups: [] }
      days.push(day)
    }

    let group = day.groups.at(-1)
    if (!group || !belongsToGroup(change, group)) {
      group = createGroup(change)
      day.groups.push(group)
    }

    addChangeToGroup(change, group)
  }

  return days
}

function belongsToGroup(change: RecentChange, group: ChangeGroup) {
  return change.authorId === group.authorId && change.tokenName === group.tokenName && change.space === group.space
}

function createGroup(change: RecentChange): ChangeGroup {
  return {
    authorId: change.authorId,
    author: change.author ?? 'Someone',
    tokenName: change.tokenName,
    space: change.space,
    time: change.createdAt,
    pages: [],
  }
}

function addChangeToGroup(change: RecentChange, group: ChangeGroup) {
  const isFirstVersion = change.version === 1
  const page = group.pages.find((other) => other.path === change.path)
  if (page) {
    page.saves++
    page.isNew ||= isFirstVersion
  } else {
    group.pages.push({ path: change.path, title: change.title, saves: 1, isNew: isFirstVersion })
  }
}

function getDayName(time: string, now: Date) {
  const daysAgo = getDaysAgo(time, now)
  if (daysAgo === 0) return 'Today'
  if (daysAgo === 1) return 'Yesterday'
  return new Date(time).toLocaleDateString(undefined, { weekday: 'long', day: 'numeric', month: 'long' })
}

/** Counts calendar days: last night was one day ago. */
function getDaysAgo(time: string, now: Date) {
  const difference = getStartOfDay(now).getTime() - getStartOfDay(new Date(time)).getTime()
  // Rounded, because a day has 23 or 25 hours when the clocks change.
  return Math.round(difference / DAY_MS)
}

function getStartOfDay(time: Date) {
  return new Date(time.getFullYear(), time.getMonth(), time.getDate())
}

/** For the last seven days. */
export function getWeekTotals(changes: RecentChange[], now = new Date()) {
  const changesThisWeek = changes.filter((change) => getDaysAgo(change.createdAt, now) < DAYS_IN_WEEK)
  const changedPages = new Set(changesThisWeek.map((change) => `${change.space}/${change.path}`))
  const savesByAgents = changesThisWeek.filter((change) => change.tokenName).length
  return {
    pages: changedPages.size,
    saves: changesThisWeek.length,
    savesByPeople: changesThisWeek.length - savesByAgents,
    savesByAgents,
  }
}

/** For the last 28 days, today last. */
export function countSavesPerDay(changes: RecentChange[], now = new Date()) {
  const counts = Array<number>(DAYS_SHOWN).fill(0)
  for (const change of changes) {
    const index = DAYS_SHOWN - 1 - getDaysAgo(change.createdAt, now)
    if (index >= 0) counts[index]!++
  }
  return counts
}
