import { expect, test } from 'vitest'
import type { RecentChange } from '../api'
import { countSavesPerDay, getWeekTotals, groupChangesByDay } from './changes-by-day'

const HOUR_MS = 3_600_000
const now = new Date(2026, 4, 20, 15)

interface ChangeOptions {
  path: string
  version: number
  hoursAgo: number
  tokenName?: string
}

function createChange({ path, version, hoursAgo, tokenName }: ChangeOptions): RecentChange {
  return {
    space: 'docs',
    path,
    title: path,
    version,
    authorId: 'Anna',
    author: 'Anna',
    tokenName: tokenName ?? null,
    createdAt: new Date(now.getTime() - hoursAgo * HOUR_MS).toISOString(),
  }
}

const changes = [
  createChange({ path: 'a.md', version: 3, hoursAgo: 1 }),
  createChange({ path: 'a.md', version: 2, hoursAgo: 2 }),
  createChange({ path: 'b.md', version: 1, hoursAgo: 3 }),
  createChange({ path: 'a.md', version: 1, hoursAgo: 4, tokenName: 'Agent' }),
  createChange({ path: 'c.md', version: 5, hoursAgo: 20 }),
  createChange({ path: 'c.md', version: 4, hoursAgo: 24 * 10 }),
]

test('changes that someone made one after the other are one group', () => {
  const days = groupChangesByDay(changes, now)
  expect(days.map((day) => day.groups.length)).toEqual([2, 1, 1])
  expect(days.slice(0, 2).map((day) => day.name)).toEqual(['Today', 'Yesterday'])

  const [byAnna, byAgent] = days[0]!.groups
  expect(byAnna!.pages).toEqual([
    { path: 'a.md', title: 'a.md', saves: 2, isNew: false },
    { path: 'b.md', title: 'b.md', saves: 1, isNew: true },
  ])
  expect(byAgent!.tokenName).toBe('Agent')
})

test('totals of a week and saves per day', () => {
  expect(getWeekTotals(changes, now)).toEqual({ pages: 3, saves: 5, savesByPeople: 4, savesByAgents: 1 })

  const savesPerDay = countSavesPerDay(changes, now)
  const [today, yesterday, tenDaysAgo] = [savesPerDay[27], savesPerDay[26], savesPerDay[17]]
  expect([today, yesterday, tenDaysAgo]).toEqual([4, 1, 1])
})
