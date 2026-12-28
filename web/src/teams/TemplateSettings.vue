<script setup lang="ts">
import { onMounted, ref, useTemplateRef } from 'vue'
import { api, createTeamApi, type Template } from '../api'
import { showMessage } from '../ui/messages'
import { openConfirmation, openDialog } from '../ui/open-dialog'

const props = defineProps<{ team: string }>()
const teamApi = createTeamApi(props.team)

const templates = ref<Template[]>([])
const fileInput = useTemplateRef<HTMLInputElement>('fileInput')
onMounted(loadTemplates)

async function loadTemplates() {
  templates.value = await teamApi.getTemplates()
}

async function addTemplate() {
  const input = fileInput.value!
  const file = input.files?.[0]
  input.value = '' // allows choosing the same file again
  if (!file) return

  const values = await openDialog({
    title: 'Add a template',
    button: 'Add',
    fields: [
      {
        name: 'name',
        label: 'Name',
        value: file.name.replace(/\.do[ct]x$/i, ''),
        hint: 'A template with the same name is replaced.',
      },
    ],
  })
  if (!values) return

  await teamApi.addTemplate(values.name!, file)
  showMessage('Template added.')
  await loadTemplates()
}

async function deleteTemplate(template: Template) {
  const isConfirmed = await openConfirmation({
    title: `Remove ${template.name}?`,
    text: 'Existing documents are not affected.',
    button: 'Remove',
    isDangerous: true,
  })
  if (!isConfirmed) return

  try {
    await teamApi.deleteTemplate(template.id)
  } finally {
    await loadTemplates() // also after an error, because the template may already be gone
  }
}
</script>

<template>
  <section class="sheet">
    <div>
      <p class="quiet">
        A template is a Word document with placeholders, such as
        <code v-pre>{{Title}}</code> and <code v-pre>{{Content}}</code>.
      </p>
    </div>
    <ul v-if="templates.length > 0" class="rows">
      <li v-for="template in templates" :key="template.id" class="row">
        <span class="grow">
          <strong>{{ template.name }}</strong>
          <span v-if="template.fields.length > 0" class="quiet">Fields: {{ template.fields.join(', ') }}</span>
        </span>
        <span class="actions">
          <button class="bare" @click="teamApi.downloadTemplate(template.id)">Download</button>
          <button class="bare danger" @click="deleteTemplate(template)">Remove</button>
        </span>
      </li>
    </ul>
    <footer>
      <button class="bare start" @click="api.downloadBuiltInTemplate()">Download default template</button>
      <button class="button primary" @click="fileInput?.click()">Add a template</button>
      <input ref="fileInput" type="file" accept=".docx,.dotx" hidden aria-label="Template file" @change="addTemplate" />
    </footer>
  </section>
</template>

<style scoped>
code { font: 12px var(--mono); }
.start { margin-left: -0.55rem; }
</style>
