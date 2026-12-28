<script setup lang="ts">
// The dialog of open-dialog.ts. App.vue has the only one.
import { X } from '@lucide/vue'
import { nextTick, reactive, useTemplateRef, watch } from 'vue'
import { dialogRequest, type DialogValues } from './open-dialog'
import Select from './Select.vue'

const dialog = useTemplateRef<HTMLDialogElement>('dialog')
const values = reactive<DialogValues>({})

watch(dialogRequest, async (request) => {
  if (!request) {
    dialog.value?.close()
    return
  }

  for (const field of request.fields) {
    values[field.name] = field.value ?? field.choices?.[0]?.value ?? ''
  }
  await nextTick()
  dialog.value?.showModal()
  dialog.value?.querySelector<HTMLElement>('input, .select, .button.primary')?.focus()
  dialog.value?.querySelector('input')?.select()
})

function confirm() {
  const request = dialogRequest.value
  if (!request) return

  const trimmedValues: DialogValues = {}
  for (const { name } of request.fields) trimmedValues[name] = values[name]!.trim()
  request.close(trimmedValues)
}

function cancel() {
  dialogRequest.value?.close(null)
}
</script>

<template>
  <dialog ref="dialog" class="floating dialog" @cancel.prevent="cancel">
    <form v-if="dialogRequest" class="stack" @submit.prevent="confirm">
      <header class="row">
        <h2 class="grow">{{ dialogRequest.title }}</h2>
        <button type="button" class="bare square" aria-label="Close" @click="cancel"><X class="icon" /></button>
      </header>
      <p v-if="dialogRequest.text" class="quiet">{{ dialogRequest.text }}</p>
      <label v-for="field in dialogRequest.fields" :key="field.name" class="field">
        {{ field.label }}
        <Select v-if="field.choices" v-model="values[field.name]!" :choices="field.choices" />
        <input v-else v-model="values[field.name]" class="input" />
        <small v-if="field.hint">{{ field.hint }}</small>
      </label>
      <footer class="row end">
        <button type="button" class="button" @click="cancel">Cancel</button>
        <button class="button" :class="dialogRequest.isDangerous ? 'danger' : 'primary'">{{ dialogRequest.button }}</button>
      </footer>
    </form>
  </dialog>
</template>

<style scoped>
header { margin: -0.4rem -0.5rem -0.25rem 0; }
footer { margin-top: 0.25rem; }
</style>
