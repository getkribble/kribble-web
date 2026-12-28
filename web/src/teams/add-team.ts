import { api } from '../api'
import { router } from '../router'
import { createSlug } from '../space/add-space'
import { openDialog } from '../ui/open-dialog'

/** Only administrators can add teams. */
export async function addTeam() {
  const values = await openDialog({
    title: 'New team',
    button: 'Create',
    fields: [{ name: 'name', label: 'Name' }],
  })
  if (!values?.name) return

  const team = await api.addTeam(values.name, createSlug(values.name))
  await router.push(`/teams/${team.slug}`)
}
