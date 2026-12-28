import { type EditorState, Facet, StateEffect, StateField } from '@codemirror/state'
import { EditorView } from '@codemirror/view'
import { getSyntaxRanges, type Page, type PageLocation, parsePage, type SyntaxRange } from '../engine'
import { createDecorations, type PageDecorations } from './decorations'

interface PageState extends PageDecorations {
  page: Page
  syntaxRanges: SyntaxRange[]
  isFocused: boolean
}

const DEFAULT_LOCATION: PageLocation = { path: 'page.md', pagesAddress: '', filesAddress: '' }

/** The location of the page, to resolve its pictures. */
export const pageLocation = Facet.define<PageLocation, PageLocation>({
  combine: (locations) => locations[0] ?? DEFAULT_LOCATION,
})

const setFocused = StateEffect.define<boolean>()

const pageStateField = StateField.define<PageState>({
  create(state) {
    const page = parsePage(state.doc.toString())
    return createPageState(state, page, getSyntaxRanges(page), false)
  },

  update(pageState, transaction) {
    let { isFocused } = pageState
    for (const effect of transaction.effects) {
      if (effect.is(setFocused)) isFocused = effect.value
    }

    if (transaction.docChanged) {
      const page = parsePage(transaction.state.doc.toString())
      return createPageState(transaction.state, page, getSyntaxRanges(page), isFocused)
    }
    if (transaction.selection || isFocused !== pageState.isFocused) {
      return createPageState(transaction.state, pageState.page, pageState.syntaxRanges, isFocused)
    }
    return pageState
  },

  provide: (field) => [
    EditorView.decorations.from(field, (pageState) => pageState.decorations),
    EditorView.blockWrappers.from(field, (pageState) => pageState.blockWrappers),
    // The cursor and Backspace go over them in one step.
    EditorView.atomicRanges.of((view) => view.state.field(field).lineWraps),
  ],
})

function createPageState(
  state: EditorState,
  page: Page,
  syntaxRanges: SyntaxRange[],
  isFocused: boolean,
): PageState {
  const pageDecorations = createDecorations(state, syntaxRanges, {
    isFocused,
    location: state.facet(pageLocation),
  })
  return { page, syntaxRanges, isFocused, ...pageDecorations }
}

export function getEditorPage(state: EditorState) {
  return state.field(pageStateField).page
}

export function getEditorSyntaxRanges(state: EditorState) {
  return state.field(pageStateField).syntaxRanges
}

export function isCursorInCode(state: EditorState) {
  const cursor = state.selection.main.head
  return getEditorSyntaxRanges(state).some((range) => {
    const isCode = range.kind === 'code-block' || range.kind === 'drawing'
    return isCode && range.from < cursor && cursor <= range.to
  })
}

export const pageStateExtension = [
  pageStateField,
  EditorView.focusChangeEffect.of((_, isFocused) => setFocused.of(isFocused)),
]
