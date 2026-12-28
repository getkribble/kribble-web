/** Leaves the browser enough time to read the file. */
const OBJECT_URL_LIFETIME_MS = 60_000

export function saveFile(file: Blob, name: string) {
  const link = document.createElement('a')
  link.href = URL.createObjectURL(file)
  link.download = name
  link.click()
  setTimeout(() => URL.revokeObjectURL(link.href), OBJECT_URL_LIFETIME_MS)
}

/** Null when the user cancels. `accept` lists file extensions, such as ".md,.zip". */
export function pickFile(accept: string) {
  const input = document.createElement('input')
  input.type = 'file'
  input.accept = accept

  return new Promise<File | null>((resolve) => {
    input.onchange = () => resolve(input.files?.[0] ?? null)
    input.oncancel = () => resolve(null)
    input.click()
  })
}

/** True for a key without modifiers such as Ctrl, outside of text inputs. */
export function isPlainShortcut(event: KeyboardEvent) {
  const hasModifier = event.ctrlKey || event.metaKey || event.altKey
  const target = event.target as HTMLElement
  const takesText = target.closest('input, textarea, [contenteditable], dialog') !== null
  return !hasModifier && !takesText
}
