// Shows the engine's HTML at once. Code gets its colours when their languages have loaded.
import type { Directive } from 'vue'
import { loadLanguages, renderColouredCode } from '../engine'

/** Replaces v-html for the engine's HTML. This is safe, because the engine escapes all user input. */
export const vPageHtml: Directive<HTMLElement, string> = {
  beforeMount: (element, { value }) => showPageHtml(element, value),
  beforeUpdate(element, { value, oldValue }) {
    if (value !== oldValue) showPageHtml(element, value)
  },
}

export function showPageHtml(element: HTMLElement, html: string) {
  element.innerHTML = html
  void colourCode(element)
}

/** Changes only the code, because the user may have scrolled, opened a tab or selected text meanwhile. */
async function colourCode(element: HTMLElement) {
  const codes = [...element.querySelectorAll<HTMLElement>('code[data-language]')]
  await Promise.all(codes.map(async (code) => {
    const language = code.dataset.language!
    await loadLanguages([language])
    code.innerHTML = renderColouredCode({ language, text: code.textContent! })
  }))
}
