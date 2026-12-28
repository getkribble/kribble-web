import { EditorView } from '@codemirror/view'
import { toLinkAddress } from '../paths'
import { convertHtmlToMarkdown } from './html-to-markdown'
import { isCursorInCode } from './page-state'
import type { Uploads } from './uploads'

/** Detects text that is already markdown. List items don't count, because Word's plain text has them too. */
const MARKDOWN_SYNTAX = /^#{1,6} \S|^ {0,3}(```|~~~|:::)|^> \[!|\*\*\S.*?\S?\*\*|\]\([^)\s]+\)|^\|? *:?-{3,}:? *\|/m
const STARTS_WITH_BLOCK_SYNTAX = /^(#{1,6} |[-*+] |\d+\. |> |```|\||---$)/
/** A line with only the mark of a heading, list item or task. */
const EMPTY_HEADING_OR_ITEM = /^\s*(#{1,6}|[-*+]|\d+[.)]) (\[ \] )?$/

export function createPasteHandler(uploads: Uploads, onError: (message: string) => void) {
  /** Each file gets its own line. */
  function insertFiles(view: EditorView, files: File[], position: number) {
    const lineBreaks = '\n'.repeat(files.length - 1)
    view.dispatch({
      changes: { from: position, insert: lineBreaks },
      selection: { anchor: position + lineBreaks.length },
      userEvent: 'input.paste',
    })
    uploads.start(view, files.map((file, index) => {
      const title = file.name.replace(/\.[^.]+$/, '').replace(/[[\]]/g, '')
      return { file, position: position + index, title }
    }))
  }

  /** Returns false when there is nothing to insert, so that the plain text is pasted. */
  function pasteHtml(view: EditorView, html: string) {
    const { markdown, pictures, missingPictures } = convertHtmlToMarkdown(html)
    if (missingPictures > 0) onError('The pictures couldn’t be pasted. Copy them one at a time.')
    if (!markdown) return missingPictures > 0

    const { text, positions } = takeOutPictures(markdown)
    const start = insertMarkdown(view, text)
    if (positions.length > 0) {
      uploads.start(view, positions.map(({ picture, position }) => {
        return { file: createFileFromDataUrl(pictures[picture]!), position: start + position, title: '' }
      }))
    }
    return true
  }

  return EditorView.domEventHandlers({
    paste(event, view) {
      const clipboard = event.clipboardData
      if (!clipboard) return false

      const plainText = clipboard.getData('text/plain')
      const html = clipboard.getData('text/html')
      const files = [...clipboard.files]

      // Word and Excel add a picture of the text to the clipboard.
      if (files.length > 0 && !plainText.trim()) {
        insertFiles(view, files, view.state.selection.main.head)
        return true
      }
      if (isCursorInCode(view.state)) return false
      if (canLinkSelection(view, plainText.trim())) {
        linkSelection(view, plainText.trim())
        return true
      }

      const isFromCodeEditor = clipboard.types.includes('vscode-editor-data')
      const isPlainText = !html || isFromCodeEditor || MARKDOWN_SYNTAX.test(plainText) || isPreformatted(html)
      return isPlainText ? false : pasteHtml(view, html)
    },

    drop(event, view) {
      const files = [...(event.dataTransfer?.files ?? [])]
      if (files.length === 0) return false

      event.preventDefault()
      const position = view.posAtCoords({ x: event.clientX, y: event.clientY })
      insertFiles(view, files, position ?? view.state.selection.main.head)
      return true
    },
  })
}

/** Returns the markdown without its pictures, and their positions. `picture` is an index. */
function takeOutPictures(markdown: string) {
  // Every second part is the index of a picture.
  const parts = markdown.split(/!\[[^\]]*\]\(picture:(\d+)\)/)
  const positions: { picture: number; position: number }[] = []
  let text = ''
  for (const [index, part] of parts.entries()) {
    if (index % 2 === 0) text += part
    else positions.push({ picture: Number(part), position: text.length })
  }
  return { text, positions }
}

/** True for a single block of code, such as from a code editor or a terminal. */
function isPreformatted(html: string) {
  const { body } = new DOMParser().parseFromString(html, 'text/html')
  if (body.children.length !== 1) return false
  return body.children[0]!.matches('pre, [style*="white-space:pre" i], [style*="white-space: pre" i]')
}

function canLinkSelection(view: EditorView, address: string) {
  const { from, to } = view.state.selection.main
  const selectedText = view.state.sliceDoc(from, to)
  const isAddress = /^https?:\/\/\S+$/.test(address)
  const canBeLinkText = selectedText.trim() !== '' && !/\n|^https?:|[[\]]/.test(selectedText)
  return isAddress && canBeLinkText
}

function linkSelection(view: EditorView, address: string) {
  const { from, to } = view.state.selection.main
  const selectedText = view.state.sliceDoc(from, to)
  view.dispatch(view.state.replaceSelection(`[${selectedText}](${toLinkAddress(address)})`))
}

/** Adds empty lines around anything but a plain paragraph. Returns where the markdown starts. */
function insertMarkdown(view: EditorView, markdown: string) {
  const { state } = view
  const { from, to } = state.selection.main
  const blocks = markdown.split('\n\n')
  const startsWithBlock = STARTS_WITH_BLOCK_SYNTAX.test(blocks[0]!)
  const endsWithBlock = STARTS_WITH_BLOCK_SYNTAX.test(blocks.at(-1)!)

  // A list pasted at an empty item, or a heading after its #, replaces the existing mark.
  const lineStart = state.doc.lineAt(from).from
  const isAfterMark = EMPTY_HEADING_OR_ITEM.test(state.sliceDoc(lineStart, from))
  const replacesMark = isAfterMark && STARTS_WITH_BLOCK_SYNTAX.test(markdown)
  const start = replacesMark ? lineStart : from

  const textBefore = state.sliceDoc(0, start)
  const textAfter = state.sliceDoc(to)
  const isAfterText = textBefore.trim() !== '' && textBefore !== '# '
  const isBeforeText = textAfter.trim() !== ''

  const lineBreaksBefore = startsWithBlock && isAfterText ? getLineBreaksAfter(textBefore) : ''
  let insert = lineBreaksBefore + markdown
  if ((endsWithBlock || blocks.length > 1) && isBeforeText) insert += getLineBreaksBefore(textAfter)

  view.dispatch({
    changes: { from: start, to, insert },
    selection: { anchor: start + insert.length },
    scrollIntoView: true,
    userEvent: 'input.paste',
  })
  return start + lineBreaksBefore.length
}

/** The line breaks missing for an empty line after the text. */
function getLineBreaksAfter(text: string) {
  if (text.endsWith('\n\n')) return ''
  return text.endsWith('\n') ? '\n' : '\n\n'
}

/** The line breaks missing for an empty line before the text. */
function getLineBreaksBefore(text: string) {
  if (text.startsWith('\n\n')) return ''
  return text.startsWith('\n') ? '\n' : '\n\n'
}

/** Parses an address such as data:image/png;base64,iVBORw0… */
function createFileFromDataUrl(url: string) {
  const comma = url.indexOf(',')
  const header = url.slice('data:'.length, comma)
  const content = url.slice(comma + 1)
  const type = header.split(';')[0]!
  const data = header.endsWith(';base64') ? decodeBase64(content) : decodeURIComponent(content)

  // image/svg+xml has the extension svg.
  const extension = type.split('/')[1]!.replace('jpeg', 'jpg').split('+')[0]!
  const name = extension === 'png' ? 'image.png' : `picture.${extension}`
  return new File([data], name, { type })
}

function decodeBase64(content: string) {
  return Uint8Array.from(atob(content), (character) => character.charCodeAt(0))
}
