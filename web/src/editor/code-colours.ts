import { type Range, StateEffect } from '@codemirror/state'
import { Decoration, type DecorationSet, type EditorView, ViewPlugin, type ViewUpdate } from '@codemirror/view'
import { getCodeColours, hasLoadedCodeLanguages, loadCodeLanguages } from '../engine'
import { getEditorPage } from './page-state'

const languagesLoaded = StateEffect.define()

class CodeColours {
  decorations!: DecorationSet
  private isDestroyed = false

  constructor(private readonly view: EditorView) {
    this.colour()
  }

  update({ docChanged, viewportChanged, transactions }: ViewUpdate) {
    const hasNewLanguages = transactions.some(({ effects }) => effects.some((effect) => effect.is(languagesLoaded)))
    if (docChanged || viewportChanged || hasNewLanguages) this.colour()
  }

  destroy() {
    this.isDestroyed = true
  }

  private colour() {
    const { state, viewport } = this.view
    const page = getEditorPage(state)
    const marks = getCodeColours(page, viewport).map((colour): Range<Decoration> =>
      Decoration.mark({ class: colour.class }).range(colour.from, colour.to))
    this.decorations = Decoration.set(marks)
    if (!hasLoadedCodeLanguages(page)) void this.colourAgainWhenLoaded(page)
  }

  private async colourAgainWhenLoaded(page: ReturnType<typeof getEditorPage>) {
    await loadCodeLanguages(page)
    if (!this.isDestroyed) this.view.dispatch({ effects: languagesLoaded.of(null) })
  }
}

export const codeColours = ViewPlugin.fromClass(CodeColours, { decorations: (plugin) => plugin.decorations })
