// Markup is hidden, and "revealed" on the lines with the cursor or selection.

import { type EditorState, type Range, type RangeSet, type Text } from '@codemirror/state'
import { BlockWrapper, Decoration, type DecorationSet, type WidgetType } from '@codemirror/view'
import { isDrawing, type PageLocation, type SyntaxRange } from '../engine'
import {
  CheckboxWidget,
  FENCE_LINE,
  FullScreenWidget,
  ImageWidget,
  RenderedWidget,
  SettingsWidget,
  TextWidget,
} from './widgets'

export interface PageDecorations {
  decorations: DecorationSet
  blockWrappers: RangeSet<BlockWrapper>
  /** Line breaks that show as a space. */
  lineWraps: DecorationSet
}

interface TextRange {
  from: number
  to: number
}

interface DecorationOptions {
  /** Nothing is revealed without the focus. */
  isFocused: boolean
  location: PageLocation
}

const BLOCK_FENCE = ':::'
const DETAILS_OPENING = ':::details'
/** At the start of a cell, with its space. */
const PIPE = /(?<=^[\s>]*)\| ?/
const TASK_ITEM = /^[-*+] \[[ xX]\]/
const TASK_ITEM_LENGTH = '- [ ]'.length

/** For the outer one of two boxes around the same lines. CodeMirror's default is 50. */
const OUTER_RANK = 60

const hidden = Decoration.replace({})

/** True for text that is replaced by a widget until the cursor is in it. */
export function isBlockWidget(range: SyntaxRange) {
  return range.kind === 'settings' || range.drawn === true
}

export function createDecorations(
  state: EditorState,
  syntaxRanges: SyntaxRange[],
  options: DecorationOptions,
): PageDecorations {
  const builder = new DecorationBuilder(state, options)
  builder.addEmptyTitle()
  for (const range of syntaxRanges) builder.addRange(range)
  builder.addBlankLines()
  return builder.build()
}

class DecorationBuilder {
  private readonly doc: Text
  private readonly decorations: Range<Decoration>[] = []
  private readonly blockWrappers: Range<BlockWrapper>[] = []
  /** The current widgets. Syntax ranges inside them are ignored. */
  private readonly blockWidgetRanges: SyntaxRange[] = []
  /** The starts of lines with code or the source of a widget. */
  private readonly codeLineStarts = new Set<number>()
  private readonly headingLineStarts = new Set<number>()
  private readonly lineWraps: Range<Decoration>[] = []
  /** The last one so far. */
  private paragraph: SyntaxRange | undefined

  constructor(
    private readonly state: EditorState,
    private readonly options: DecorationOptions,
  ) {
    this.doc = state.doc
  }

  build(): PageDecorations {
    return {
      decorations: Decoration.set(this.decorations, true),
      blockWrappers: BlockWrapper.set(this.blockWrappers, true),
      lineWraps: Decoration.set(this.lineWraps, true),
    }
  }

  addEmptyTitle() {
    if (this.doc.line(1).text === '# ') this.addLineClass(0, 'cm-nameless')
  }

  addRange(range: SyntaxRange) {
    const isInText = range.from <= range.to && range.to <= this.doc.length
    const isInBlockWidget = this.blockWidgetRanges.some((outer) => range.from >= outer.from && range.to <= outer.to)
    if (!isInText || isInBlockWidget) return
    if (isBlockWidget(range) && !this.isRevealed(range.from, range.to)) return this.addBlockWidget(range)

    switch (range.kind) {
      case 'settings':
        return this.addSource(range)
      case 'drawing':
        return this.addDrawingText(range)
      case 'table':
        return this.addTable(range)
      case 'cell':
      case 'row-end':
        return this.addCell(range)
      case 'heading':
        return this.addHeading(range, `cm-h${range.level ?? 1}`)
      case 'part':
        return this.addHeading(range, 'cm-part')
      case 'markup':
        return this.hideMarkup(range)
      case 'bold':
        return this.addTextClass(range.from, range.to, 'cm-bold')
      case 'italic':
        return this.addTextClass(range.from, range.to, 'cm-italic')
      case 'strike':
        return this.addTextClass(range.from, range.to, 'cm-strike')
      case 'code':
        return this.addTextClass(range.from, range.to, 'cm-code')
      case 'link-text':
        return this.addTextClass(range.from, range.to, 'cm-link')
      case 'image':
        return this.addImage(range)
      case 'quote':
      case 'callout':
        return this.addQuoteOrCallout(range)
      case 'item':
        return this.addListItem(range)
      case 'task':
        return this.replaceUnlessRevealed(range, new CheckboxWidget(range.name === 'done'))
      case 'divider':
        return this.replaceUnlessRevealed(range, new TextWidget('cm-divider', ''))
      case 'code-block':
        return this.addCodeBlock(range)
      case 'block':
        return this.addBlockWrapper(range, 'cm-block')
      case 'block-open':
      case 'block-close':
        return this.addBlockFence(range)
      case 'character':
        return this.replaceUnlessRevealed(range, new TextWidget('cm-character', range.name ?? ''))
      case 'paragraph':
        this.paragraph = range
        return
      case 'item-indent':
        return this.addItemIndent(range)
      case 'line-wrap':
        return this.joinLines(range)
    }
  }

  /** An empty line is as high as the space between two paragraphs, except in code. */
  addBlankLines() {
    let position = 0
    let isAfterHeading = false
    for (const lineText of this.doc.iterLines()) {
      if (lineText === '' && !this.codeLineStarts.has(position)) {
        this.addLineClass(position, isAfterHeading ? 'cm-blank cm-after-heading' : 'cm-blank')
      }
      isAfterHeading = this.headingLineStarts.has(position)
      position += lineText.length + 1
    }
  }

  private addBlockWidget(range: SyntaxRange) {
    this.blockWidgetRanges.push(range)
    const widget = this.createBlockWidget(range)
    this.decorations.push(Decoration.replace({ widget, block: true }).range(range.from, range.to))
  }

  /** The settings as text, while the cursor is in them. */
  private addSource(range: SyntaxRange) {
    this.blockWidgetRanges.push(range)
    for (const line of this.getLines(range)) {
      this.codeLineStarts.add(line.from)
      this.addLineClass(line.from, 'cm-source')
    }
  }

  /** The picture stays visible below its text, and follows the changes. */
  private addDrawingText(range: SyntaxRange) {
    this.addCodeBlock(range)
    const widget = this.createBlockWidget(range)
    this.decorations.push(Decoration.widget({ widget, block: true, side: 1 }).range(range.to))
    const firstLine = this.doc.lineAt(range.from)
    if (isDrawing(range.name!)) this.decorations.push(Decoration.widget({ widget: new FullScreenWidget(), side: 1 }).range(firstLine.to))
  }

  private createBlockWidget(range: SyntaxRange) {
    const text = this.doc.sliceString(range.from, range.to)
    return range.kind === 'settings' ? new SettingsWidget(text) : new RenderedWidget(text, this.options.location)
  }

  private addHeading({ from, to }: SyntaxRange, className: string) {
    this.headingLineStarts.add(this.doc.lineAt(from).from)
    this.addLineClass(from, `cm-heading ${className}`)
    // CodeMirror estimates the height of lines off the screen from the first line that is only text.
    // An element excludes headings, which would make the page far too long.
    this.addTextClass(from, to, 'cm-heading-text')
  }

  private hideMarkup({ from, to }: TextRange) {
    if (this.isRevealed(from, to)) this.addTextClass(from, to, 'cm-mark')
    else if (to > from) this.decorations.push(hidden.range(from, to))
  }

  /**
   * A table stays a table while the cursor is in it, with visible pipes and delimiter row, so that all of
   * it can be edited.
   */
  private addTable(range: SyntaxRange) {
    this.addBlockWrapper(range, 'cm-table-frame', OUTER_RANK)
    this.addBlockWrapper(range, 'cm-table')
  }

  private addCell({ from, to, name, alignment }: SyntaxRange) {
    const text = this.doc.sliceString(from, to)
    const isOnlyPipe = text.trim() === '|'
    const classes = ['cm-cell']
    if (name) classes.push(`cm-${name}`)
    if (alignment) classes.push(`cm-${alignment}`)
    if (isOnlyPipe) classes.push('cm-mark')
    this.addTextClass(from, to, classes.join(' '))

    const pipe = PIPE.exec(text)
    if (pipe && !isOnlyPipe) this.addTextClass(from + pipe.index, from + pipe.index + pipe[0].length, 'cm-mark cm-pipe')
  }

  /**
   * Shows the lines of a paragraph as one text, like on a page. This also applies with the cursor in it, because
   * the text would move otherwise. The keys treat the line break as a space.
   */
  private joinLines({ from, to }: SyntaxRange) {
    const space = Decoration.replace({ widget: new TextWidget('cm-character', ' ') }).range(from, to)
    this.decorations.push(space)
    this.lineWraps.push(space)
  }

  private addImage(range: SyntaxRange) {
    const { from, to } = range
    if (to === from) return

    const widget = new ImageWidget(range.name ?? '', range.title ?? '', this.options.location)
    const decoration = this.isRevealed(from, to)
      ? Decoration.widget({ widget, side: 1 }).range(to)
      : Decoration.replace({ widget }).range(from, to)
    this.decorations.push(decoration)
  }

  private addQuoteOrCallout(range: SyntaxRange) {
    const calloutKind = range.name
    if (!calloutKind) {
      this.addBlockWrapper(range, 'cm-quote')
      return
    }

    this.addBlockWrapper(range, `cm-callout cm-${calloutKind}`)
    const firstLine = this.doc.lineAt(range.from)
    const markIndex = firstLine.text.indexOf('[!')
    if (markIndex >= 0) {
      const mark = { from: firstLine.from + markIndex, to: firstLine.to }
      this.replaceUnlessRevealed(mark, new TextWidget('cm-callout-title', calloutKind[0]!.toUpperCase() + calloutKind.slice(1)))
    }
  }

  /** The range of an item is its marker, such as "-" or "1.". */
  private addListItem(range: SyntaxRange) {
    const { to } = range
    const lineStart = this.doc.lineAt(to).from
    // The spaces before a nested item belong to its marker, because the line is already indented.
    const isAfterSpaces = this.doc.sliceString(lineStart, range.from).trim() === ''
    const from = isAfterSpaces ? lineStart : range.from
    const style = `--depth: ${range.level ?? 1}`
    this.decorations.push(Decoration.line({ class: 'cm-item', attributes: { style } }).range(lineStart))

    if (range.name === 'ordered' || this.isRevealed(from, to)) return this.addTextClass(from, to, 'cm-marker')

    const isTask = TASK_ITEM.test(this.doc.sliceString(range.from, range.from + TASK_ITEM_LENGTH))
    if (isTask) {
      this.decorations.push(hidden.range(from, to + 1))
    } else {
      this.decorations.push(Decoration.replace({ widget: new TextWidget('cm-bullet', '•') }).range(from, to))
    }
  }

  /** Aligns the line with the text of its item. */
  private addItemIndent({ from, to, level = 1 }: SyntaxRange) {
    const attributes = { style: `--depth: ${level}` }
    this.decorations.push(Decoration.line({ class: 'cm-item-text', attributes }).range(from), hidden.range(from, to))
  }

  private addCodeBlock(range: SyntaxRange) {
    const lines = this.getLines(range)

    for (const [index, line] of lines.entries()) {
      const isFirst = index === 0
      const isLast = index === lines.length - 1
      // An unclosed block ends in a line of code.
      const isFence = isFirst || (isLast && FENCE_LINE.test(line.text))

      const classes = ['cm-code-line']
      if (range.kind === 'drawing') classes.push('cm-drawing-line')
      if (isFirst) classes.push('cm-first')
      if (isLast) classes.push('cm-last')
      if (isFence) classes.push('cm-fence')
      if (isFirst && range.title && range.kind !== 'drawing') classes.push('cm-named')
      this.addLineClass(line.from, classes.join(' '))
      this.codeLineStarts.add(line.from)

      if (isFence && line.length > 0 && !this.isRevealed(line.from, line.to)) {
        const title = isFirst ? getCodeTitle(range) : ''
        this.decorations.push(Decoration.replace({ widget: new TextWidget('cm-label', title) }).range(line.from, line.to))
      }
    }
  }

  /** The name of the block stays visible and the line keeps its height, to avoid layout shifts. */
  private addBlockFence(range: SyntaxRange) {
    const { from, to } = range
    this.addLineClass(from, range.kind === 'block-open' ? 'cm-block-open' : 'cm-block-close')
    this.hideMarkup({ from, to: from + BLOCK_FENCE.length })
    if (range.title) {
      const titleIndex = this.doc.sliceString(from, to).indexOf(range.title, DETAILS_OPENING.length)
      this.decorations.push(Decoration.mark({ class: 'cm-title' }).range(from + titleIndex, to))
    }
  }

  private replaceUnlessRevealed({ from, to }: TextRange, widget: WidgetType) {
    if (!this.isRevealed(from, to)) this.decorations.push(Decoration.replace({ widget }).range(from, to))
  }

  private addTextClass(from: number, to: number, className: string) {
    if (to > from) this.decorations.push(Decoration.mark({ class: className }).range(from, to))
  }

  private addLineClass(position: number, className: string) {
    this.decorations.push(Decoration.line({ class: className }).range(this.doc.lineAt(position).from))
  }

  private addBlockWrapper({ from, to }: SyntaxRange, className: string, rank?: number) {
    const wrapper = BlockWrapper.create({ tagName: 'div', attributes: { class: className }, rank })
    this.blockWrappers.push(wrapper.range(this.doc.lineAt(from).from, to))
  }

  private getLines({ from, to }: SyntaxRange) {
    const lines = []
    const lastNumber = this.doc.lineAt(to).number
    for (let number = this.doc.lineAt(from).number; number <= lastNumber; number++) lines.push(this.doc.line(number))
    return lines
  }

  /** True when the cursor or a selection is on a line of the range, or in the same paragraph. */
  private isRevealed(from: number, to: number) {
    if (!this.options.isFocused) return false
    const { paragraph } = this
    const isInParagraph = paragraph && from >= paragraph.from && to <= paragraph.to
    const start = this.doc.lineAt(isInParagraph ? paragraph.from : from).from
    const end = this.doc.lineAt(isInParagraph ? paragraph.to : to).to
    return this.state.selection.ranges.some((selected) => selected.from <= end && selected.to >= start)
  }
}

/** A file name, or else the language. For a drawing its kind comes next, as in "diagram sequence". */
function getCodeTitle({ kind, name = '', title = '' }: SyntaxRange) {
  return kind === 'drawing' ? `${name} ${title}`.trim() : title || name
}
