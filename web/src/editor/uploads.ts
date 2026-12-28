// A mark holds the place of each upload while the user types. It isn't in the text, so it can't be saved by accident.
import { EditorSelection, type EditorState, StateEffect, StateField } from '@codemirror/state'
import { Decoration, type DecorationSet, EditorView, WidgetType } from '@codemirror/view'
import { getErrorMessage } from '../errors'
import { getFolder, getRelativePath, joinPath } from '../paths'

/** Returns the path that the server stored the file at. */
export type UploadFile = (path: string, file: File) => Promise<{ path: string }>

export interface PlacedFile {
  file: File
  position: number
  /** The text of the link. */
  title: string
}

class UploadMark extends WidgetType {
  constructor(readonly name: string) {
    super()
  }

  override eq(other: UploadMark) {
    return other === this
  }

  toDOM() {
    const element = document.createElement('span')
    element.className = 'upload-mark'
    element.textContent = `Sending ${this.name}…`
    return element
  }
}

const uploadsStarted = StateEffect.define<{ mark: UploadMark; position: number }[]>()
const uploadsEnded = StateEffect.define<UploadMark[]>()

export const uploadMarks = StateField.define<DecorationSet>({
  create: () => Decoration.none,
  update(marks, transaction) {
    let newMarks = marks.map(transaction.changes)
    for (const effect of transaction.effects) {
      if (effect.is(uploadsStarted)) {
        // Text typed at the mark comes after the file.
        const add = effect.value.map(({ mark, position }) => Decoration.widget({ widget: mark, side: -1 }).range(position))
        newMarks = newMarks.update({ add, sort: true })
      } else if (effect.is(uploadsEnded)) {
        newMarks = newMarks.update({ filter: (_from, _to, { spec }) => !effect.value.includes(spec.widget as UploadMark) })
      }
    }
    return newMarks
  },
  provide: (field) => EditorView.decorations.from(field),
})

/** Undefined when the text around the mark was deleted. */
function findPosition(state: EditorState, mark: UploadMark) {
  for (const cursor = state.field(uploadMarks).iter(); cursor.value; cursor.next()) {
    if (cursor.value.spec.widget === mark) return cursor.from
  }
  return undefined
}

export class Uploads {
  private running: Promise<unknown> = Promise.resolve()

  constructor(
    private pagePath: string,
    private upload: UploadFile,
    private onError: (message: string) => void,
  ) {}

  /** Before that, the links to the files aren't in the text. */
  finish() {
    return this.running
  }

  /** Uploads files to the folder _assets next to the page, and inserts their links together. */
  start(view: EditorView, files: PlacedFile[]) {
    this.running = Promise.all([this.running, this.uploadAndInsert(view, files)])
  }

  private async uploadAndInsert(view: EditorView, files: PlacedFile[]) {
    const started = files.map(({ file, position }) => ({ mark: new UploadMark(getUploadName(file)), position }))
    view.dispatch({ effects: uploadsStarted.of(started) })
    const links = await Promise.all(files.map(({ file, title }) => this.uploadFile(file, title)))

    const { state } = view
    const marks = started.map(({ mark }) => mark)
    const changes = state.changes(marks.flatMap((mark, index) => {
      const from = findPosition(state, mark)
      return from === undefined ? [] : [{ from, insert: links[index]! }]
    }))
    const { anchor, head } = state.selection.main
    view.dispatch({
      changes,
      // A cursor at the mark moves behind the link.
      selection: EditorSelection.single(changes.mapPos(anchor, 1), changes.mapPos(head, 1)),
      effects: uploadsEnded.of(marks),
    })
  }

  /** The markdown link to the file. Empty when the upload failed. */
  private async uploadFile(file: File, title: string) {
    try {
      const uploaded = await this.upload(joinPath(getFolder(this.pagePath), `_assets/${getUploadName(file)}`), file)
      const imageMark = file.type.startsWith('image/') ? '!' : ''
      return `${imageMark}[${title}](${getRelativePath(this.pagePath, uploaded.path)})`
    } catch (error) {
      this.onError(getErrorMessage(error))
      return ''
    }
  }
}

/** Removes characters that paths and links can't contain. */
export function getUploadName(file: { name: string }, now = new Date()) {
  const name = file.name
    .normalize('NFC')
    .replace(/[\\/:*?"<>|#%()[\]\s\p{Cc}]+/gu, '-')
    .replace(/^[-.]+|[-.]+$/g, '')

  // Browsers name every pasted picture image.png.
  const hasOwnName = name !== '' && name !== 'image.png'
  if (hasOwnName) return name

  const time = now.toISOString().slice(0, 'yyyy-mm-ddThh:mm:ss'.length).replace(/[T:]/g, '-')
  return `picture-${time}.png`
}
