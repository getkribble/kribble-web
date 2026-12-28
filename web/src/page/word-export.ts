import type { Template } from '../api'
import type { SpaceState } from '../space/space'
import { type DialogValues, openDialog } from '../ui/open-dialog'

export async function exportToWord(space: SpaceState, path: string, pageSettings: Record<string, string>) {
  const templates = await space.api.getTemplates()

  let template: Template | undefined
  if (templates.length > 0) {
    const choices = templates.map(({ id, name }) => ({ value: id, label: name }))
    const values = await openDialog({
      title: 'Export to Word',
      button: 'Continue',
      fields: [{ name: 'template', label: 'Template', choices: [...choices, { value: '', label: 'Plain' }] }],
    })
    if (!values) return
    template = templates.find(({ id }) => id === values.template)
  }

  let fields: DialogValues = {}
  if (template && template.fields.length > 0) {
    const values = await openDialog({
      title: `Export with ${template.name}`,
      text: 'Prefilled with values from the page settings.',
      button: 'Export',
      fields: template.fields.map((name) => ({ name, label: name, value: findSetting(pageSettings, name) })),
    })
    if (!values) return
    fields = values
  }

  await space.api.downloadWordDocument(path, template?.id, fields)
}

function findSetting(settings: Record<string, string>, name: string) {
  const entry = Object.entries(settings).find(([key]) => key.toLowerCase() === name.toLowerCase())
  return entry?.[1]
}
