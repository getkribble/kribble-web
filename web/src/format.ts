const MINUTE_MS = 60_000
const HOUR_MINUTES = 60
const DAY_MINUTES = 24 * HOUR_MINUTES
const WEEK_MINUTES = 7 * DAY_MINUTES

const NAME_COLOURS = ['#d97706', '#2563eb', '#16a34a', '#db2777', '#7c3aed', '#0891b2', '#dc2626', '#4f46e5']

/** "5m ago", or the date after a week. */
export function formatTimeAgo(time: string) {
  const minutes = Math.floor((Date.now() - new Date(time).getTime()) / MINUTE_MS)
  if (minutes < 1) return 'just now'
  if (minutes < HOUR_MINUTES) return `${minutes}m ago`
  if (minutes < DAY_MINUTES) return `${Math.floor(minutes / HOUR_MINUTES)}h ago`
  if (minutes < WEEK_MINUTES) return `${Math.floor(minutes / DAY_MINUTES)}d ago`
  return new Date(time).toLocaleDateString(undefined, { day: 'numeric', month: 'short', year: 'numeric' })
}

export function formatDateTime(time: string) {
  return new Date(time).toLocaleString(undefined, { dateStyle: 'medium', timeStyle: 'short' })
}

/** "1 page", "1,200 pages". */
export function formatCount(count: number, singular: string, plural = `${singular}s`) {
  return `${count.toLocaleString()} ${count === 1 ? singular : plural}`
}

/** The same name always gets the same colour. */
export function getNameColour(name: string) {
  let hash = 7
  for (const letter of name) hash = (hash * 31 + letter.codePointAt(0)!) >>> 0
  return NAME_COLOURS[hash % NAME_COLOURS.length]!
}
