import { shallowRef } from 'vue'

export interface DialogField {
  name: string
  label: string
  value?: string
  hint?: string
  /** Makes the field a selection. */
  choices?: { value: string; label: string }[]
}

interface DialogOptions {
  title: string
  text?: string
  fields?: DialogField[]
  button: string
  isDangerous?: boolean
}

/** The entered values, by field name. */
export type DialogValues = Record<string, string>

interface DialogRequest extends DialogOptions {
  fields: DialogField[]
  close(values: DialogValues | null): void
}

export const dialogRequest = shallowRef<DialogRequest | null>(null)

/** Null when the user cancels. */
export function openDialog(options: DialogOptions) {
  return new Promise<DialogValues | null>((resolve) => {
    dialogRequest.value = {
      ...options,
      fields: options.fields ?? [],
      close(values) {
        dialogRequest.value = null
        resolve(values)
      },
    }
  })
}

/** True when the user confirms. */
export async function openConfirmation(options: Omit<DialogOptions, 'fields'>) {
  const values = await openDialog(options)
  return values !== null
}
