import { api, type Role } from '../api'
import { router } from '../router'
import { currentTeam } from '../teams/teams-and-spaces'
import { openDialog } from '../ui/open-dialog'

export const TEAM_ROLE_CHOICES: { value: Role; label: string }[] = [
  { value: 'writer', label: 'Read and write' },
  { value: 'reader', label: 'Read' },
  { value: 'none', label: 'No access' },
]

/** Adds a space to the current team. */
export async function addSpace() {
  const team = currentTeam.value!
  const nameHint = team.isPersonal ? 'Only you can open your personal spaces.' : 'A space is a group of pages with the same access.'
  const nameField = { name: 'name', label: 'Name', hint: nameHint }
  const accessField = { name: 'teamRole', label: `Access for everyone in ${team.name}`, choices: TEAM_ROLE_CHOICES }
  const values = await openDialog({
    title: 'New space',
    button: 'Create',
    fields: team.isPersonal ? [nameField] : [nameField, accessField],
  })
  if (!values?.name) return

  const space = await api.addSpace({
    name: values.name,
    slug: createSlug(values.name),
    team: team.slug,
    teamRole: team.isPersonal ? 'writer' : (values.teamRole as Role),
  })
  await router.push(`/s/${space.slug}/`)
}

/** Converts a name to lowercase letters without accents, numbers and dashes. */
export function createSlug(name: string) {
  const slug = name
    .normalize('NFD')
    .replace(/\p{M}/gu, '')
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, '-')
    .replace(/^-|-$/g, '')
  return slug || 'unnamed'
}
