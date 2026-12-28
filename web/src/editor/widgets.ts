import { StateEffect } from '@codemirror/state'
import { type EditorView, WidgetType } from '@codemirror/view'
import { handleBlockClick, showBlocks } from '../page-ui'
import { type PageLocation, renderHtml } from '../engine'
import { showPageHtml } from '../page/page-html'
import { findClickedPlace, getColumn } from '../page/page-place'

/** Opens the drawing at this position in full screen. */
export const drawingOpened = StateEffect.define<number>()

/** The first or last line of code, also in a quote. */
export const FENCE_LINE = /^[ >]*(```|~~~)/

function createElement(tag: string, className: string, text = '') {
  const element = document.createElement(tag)
  element.className = className
  element.textContent = text
  return element
}

/** Puts the cursor into the text of a widget on a click. `offset` is the position in that text. */
function openOnClick(element: HTMLElement, view: EditorView, offset = 0) {
  element.addEventListener('mousedown', (event) => {
    event.preventDefault()
    openWidget(element, view, offset)
  })
}

function openWidget(element: HTMLElement, view: EditorView, offset: number) {
  const position = Math.min(view.posAtDOM(element) + offset, view.state.doc.length)
  view.focus() // first, because blocks only open in a focused editor
  view.dispatch({ selection: { anchor: position }, scrollIntoView: true })
}

/** A part of the page as the engine renders it: a table, a drawing, or a block such as tabs. */
export class RenderedWidget extends WidgetType {
  constructor(readonly text: string, readonly location: PageLocation) {
    super()
  }

  override eq(other: RenderedWidget) {
    return other.text === this.text && other.location.path === this.location.path
  }

  toDOM(view: EditorView) {
    const element = createElement('div', 'page cm-rendered')
    showPageHtml(element, renderHtml(this.text, this.location))
    showBlocks(element)

    element.addEventListener('mousedown', (event) => {
      event.preventDefault()
      const isForReading = (event.target as Element).closest('button:not(.copy), summary')
      if (!isForReading) this.open(event, element, view)
    })
    element.addEventListener('click', (event) => {
      const isInLink = (event.target as Element).closest('a')
      if (isInLink) event.preventDefault()
      handleBlockClick(event, element)
      view.requestMeasure()
    })
    // Opened details and pictures that load late move the lines below.
    for (const type of ['toggle', 'load']) {
      element.addEventListener(type, () => view.requestMeasure(), { capture: true })
    }
    return element
  }

  /** Puts the cursor at the clicked position in the text. */
  private open(event: MouseEvent, element: HTMLElement, view: EditorView) {
    const place = findClickedPlace(event)
    const lines = this.text.split('\n')
    if (FENCE_LINE.test(lines[0]!)) {
      // Parts of a drawing have no line numbers.
      openWidget(element, view, lines[0]!.length + 1)
      return
    }
    if (!place || place.line > lines.length) {
      openWidget(element, view, 0)
      return
    }
    const linesBefore = lines.slice(0, place.line - 1)
    const lineStart = linesBefore.reduce((length, line) => length + line.length + 1, 0)
    const column = getColumn(lines[place.line - 1]!, place.textBefore)
    openWidget(element, view, lineStart + column)
  }

  override ignoreEvent() {
    return true
  }
}

export class ImageWidget extends WidgetType {
  constructor(readonly address: string, readonly alt: string, readonly location: PageLocation) {
    super()
  }

  override eq(other: ImageWidget) {
    return other.address === this.address && other.alt === this.alt && other.location.path === this.location.path
  }

  toDOM(view: EditorView) {
    // The engine resolves the relative address.
    const rendered = createElement('span', '')
    rendered.innerHTML = renderHtml(`![](<${this.address}>)`, this.location)
    const image = rendered.querySelector('img')
    if (!image) return createElement('span', 'cm-label', this.alt)

    image.className = 'cm-picture'
    image.alt = this.alt
    image.loading = 'eager'
    image.addEventListener('load', () => view.requestMeasure())
    openOnClick(image, view)
    return image
  }
}

export class SettingsWidget extends WidgetType {
  constructor(readonly text: string) {
    super()
  }

  override eq(other: SettingsWidget) {
    return other.text === this.text
  }

  toDOM(view: EditorView) {
    const settings = this.text.split('\n').slice(1, -1).filter((line) => line.trim())
    const element = createElement('div', 'cm-settings', settings.join('  ·  ') || 'Page settings')
    openOnClick(element, view, '---\n'.length)
    return element
  }
}

/** Text in place of markup, such as the title of a callout, or a bullet. */
export class TextWidget extends WidgetType {
  constructor(readonly className: string, readonly text: string) {
    super()
  }

  override eq(other: TextWidget) {
    return other.className === this.className && other.text === this.text
  }

  toDOM() {
    return createElement('span', this.className, this.text)
  }

  /** A click puts the cursor there. */
  override ignoreEvent() {
    return false
  }
}

export class FullScreenWidget extends WidgetType {
  override eq() {
    return true
  }

  toDOM(view: EditorView) {
    const button = createElement('button', 'cm-full-screen')
    button.title = 'Full screen'
    button.addEventListener('mousedown', (event) => event.preventDefault())
    button.addEventListener('click', () => view.dispatch({ effects: drawingOpened.of(view.posAtDOM(button)) }))
    return button
  }

  override ignoreEvent() {
    return true
  }
}

export class CheckboxWidget extends WidgetType {
  constructor(readonly isChecked: boolean) {
    super()
  }

  override eq(other: CheckboxWidget) {
    return other.isChecked === this.isChecked
  }

  toDOM(view: EditorView) {
    const checkbox = document.createElement('input')
    checkbox.type = 'checkbox'
    checkbox.checked = this.isChecked
    checkbox.className = 'cm-checkbox'
    checkbox.addEventListener('mousedown', (event) => {
      event.preventDefault()
      // The text is [ ] or [x], so the character after the bracket changes.
      const position = view.posAtDOM(checkbox) + 1
      view.dispatch({ changes: { from: position, to: position + 1, insert: this.isChecked ? ' ' : 'x' } })
    })
    return checkbox
  }

  override ignoreEvent() {
    return true
  }
}
