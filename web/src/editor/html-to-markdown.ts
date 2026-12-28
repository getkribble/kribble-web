// Colours, sizes and other formatting that markdown doesn't have are dropped.

import { toLinkAddress } from '../paths'

export interface ConvertedHtml {
  markdown: string
  /** The addresses of the pictures in the HTML. The markdown has them as ![name](picture:0) and so on. */
  pictures: string[]
  /** How many pictures the source left out, like Word does. */
  missingPictures: number
}

export function convertHtmlToMarkdown(html: string): ConvertedHtml {
  const { body } = new DOMParser().parseFromString(html, 'text/html')
  for (const element of body.querySelectorAll(NOT_TEXT_SELECTOR)) element.remove()
  convertWordLists(body)

  const converter = new HtmlConverter()
  const markdown = converter.convertBlocks(body).join('\n\n')
  return { markdown, pictures: converter.pictures, missingPictures: converter.missingPictures }
}

const BLOCK_SELECTOR = [
  'address, article, aside, blockquote, dd, details, div, dl, dt, figure, figcaption, footer, form',
  'h1, h2, h3, h4, h5, h6, header, hr, li, main, nav, ol, p, pre, section, summary, table, ul',
].join(', ')

const NOT_TEXT_SELECTOR = [
  'button, head, link, meta, noscript, script, select, style, svg, template, textarea, title',
  '[hidden], [aria-hidden="true"]',
].join(', ')

const CHECKBOX_SELECTOR = [
  ':scope > input[type=checkbox]',
  ':scope > label > input[type=checkbox]',
  ':scope > p > input[type=checkbox]',
].join(', ')

const BOLD_WEIGHT = 600

interface TextStyle {
  isBold: boolean
  isItalic: boolean
  isStruck: boolean
  /** Empty without a link. */
  link: string
}

const PLAIN_STYLE: TextStyle = { isBold: false, isItalic: false, isStruck: false, link: '' }

interface TextRun {
  text: string
  style: TextStyle
  /** True for code, pictures and line breaks, whose text needs no escaping. */
  isMarkdown: boolean
}

class HtmlConverter {
  readonly pictures: string[] = []
  missingPictures = 0

  /** Returns the markdown of each block. Text between blocks becomes paragraphs. */
  convertBlocks(parent: Element): string[] {
    const blocks: string[] = []
    let paragraph: TextRun[] = []

    function endParagraph() {
      const markdown = convertRunsToMarkdown(paragraph)
      // Escapes text that looks like a heading or a block.
      if (markdown) blocks.push(markdown.replace(/^(#{1,6} |:::)/, '\\$1'))
      paragraph = []
    }

    for (const node of parent.childNodes) {
      if (node instanceof Element && isBlock(node)) {
        endParagraph()
        blocks.push(...this.convertBlock(node))
      } else {
        paragraph.push(...this.readRuns(node, PLAIN_STYLE))
      }
    }
    endParagraph()
    return blocks
  }

  private convertBlock(element: Element): string[] {
    if (element instanceof HTMLHeadingElement) return this.convertHeading(element)
    if (element instanceof HTMLHRElement) return ['---']
    if (element instanceof HTMLPreElement) return [convertCodeBlock(element)]
    if (element instanceof HTMLUListElement || element instanceof HTMLOListElement) return this.convertList(element)
    if (element instanceof HTMLTableElement) return this.convertTable(element)
    if (element.matches('blockquote')) return this.convertQuote(element)
    return this.convertBlocks(element)
  }

  private convertHeading(heading: HTMLHeadingElement) {
    const level = Number(heading.tagName.slice(1))
    const runs = this.readRuns(heading, PLAIN_STYLE)
    // Headings are already bold.
    const plainRuns = runs.map((run) => ({ ...run, style: { ...run.style, isBold: false } }))
    const text = convertRunsToMarkdown(plainRuns).replace(/\s*\n/g, ' ')
    return text ? [`${'#'.repeat(level)} ${text}`] : []
  }

  private convertQuote(quote: Element) {
    const blocks = this.convertBlocks(quote)
    if (blocks.length === 0) return []

    const lines = blocks.join('\n\n').split('\n')
    return [lines.map((line) => `> ${line}`.replace(/ $/, '')).join('\n')]
  }

  private convertList(list: Element): string[] {
    const items: string[] = []
    let number = list instanceof HTMLOListElement ? list.start : 0

    for (const child of list.children) {
      const marker = list instanceof HTMLOListElement ? `${number}. ` : '- '
      const indent = ' '.repeat(marker.length)

      // Google Docs puts a nested list next to the items, not inside one.
      const isInnerList = child.matches('ul, ol')
      const blocks = isInnerList ? this.convertList(child) : this.convertBlocks(child)
      if (blocks.length === 0) continue

      const text = indentFollowingLines(joinItemBlocks(blocks), indent)
      if (isInnerList && items.length > 0) {
        items.push(indent + text)
      } else {
        items.push(marker + getTaskMark(child) + text)
        number++
      }
    }
    return items.length > 0 ? [items.join('\n')] : []
  }

  private convertTable(table: HTMLTableElement): string[] {
    const grid = createCellGrid(table)
    const width = Math.max(0, ...grid.map((row) => row.length))

    // Tables with one column are only for layout.
    if (width < 2) return grid.flatMap(([cell]) => (cell ? this.convertBlocks(cell) : []))

    const rows = grid
      .map((row, rowIndex) => Array.from({ length: width }, (_, column) => {
        const text = this.convertCell(row[column])
        // The first row is the header, which is already bold.
        return rowIndex === 0 ? text.replace(/^\*\*([^*]+)\*\*$/, '$1') : text
      }))
      .filter((row) => row.some((text) => text !== ''))
    if (rows.length === 0) return []

    const usedColumns = [...Array(width).keys()].filter((column) => rows.some((row) => row[column] !== ''))
    const lines = rows.map((row) => `| ${usedColumns.map((column) => row[column]).join(' | ')} |`)
    const separator = `| ${usedColumns.map(() => '---').join(' | ')} |`
    return [[lines[0], separator, ...lines.slice(1)].join('\n')]
  }

  /** A cell on one line. */
  private convertCell(cell: HTMLTableCellElement | null | undefined) {
    if (!cell) return ''
    return this.convertBlocks(cell).join(' ').replace(/\\?\n\s*/g, ' ').replace(/\|/g, '\\|')
  }

  private readRuns(node: Node, style: TextStyle): TextRun[] {
    if (node instanceof Text) return [{ text: node.data.replace(/\s+/g, ' '), style, isMarkdown: false }]
    if (!(node instanceof HTMLElement)) return []
    if (node instanceof HTMLBRElement) return [{ text: '\n', style, isMarkdown: true }]
    if (node instanceof HTMLImageElement) return this.readImage(node, style)
    if (node.matches('code, kbd, samp, tt')) return readInlineCode(node, style)

    const innerStyle = getInnerStyle(node, style)
    return [...node.childNodes].flatMap((child) => this.readRuns(child, innerStyle))
  }

  private readImage(image: HTMLImageElement, style: TextStyle): TextRun[] {
    const address = image.getAttribute('src') ?? ''
    const alt = image.alt.replace(/[[\]\s]+/g, ' ').trim()

    const isEmoji = /^\p{Extended_Pictographic}/u.test(alt)
    if (isEmoji) return [{ text: alt, style, isMarkdown: false }]

    const isTrackingPixel = image.getAttribute('width') === '1'
    if (isTrackingPixel) return []

    if (/^https?:/i.test(address)) return [{ text: `![${alt}](${toLinkAddress(address)})`, style, isMarkdown: true }]

    if (/^data:image\//i.test(address)) {
      const index = this.pictures.length
      this.pictures.push(address)
      return [{ text: `![${alt}](picture:${index})`, style, isMarkdown: true }]
    }

    this.missingPictures++
    return []
  }
}

// ---- blocks ----

function isBlock(element: Element) {
  if (element.matches(BLOCK_SELECTOR)) return true
  // Google Docs wraps everything in a <b>. A link around blocks stays a link.
  return !element.matches('a') && element.querySelector(BLOCK_SELECTOR) !== null
}

function convertCodeBlock(element: Element) {
  for (const lineBreak of element.querySelectorAll('br')) lineBreak.replaceWith('\n')
  const code = element.textContent.replace(/\n$/, '')

  // Websites have the language in the class of the code or of an element around it.
  const elements = [element, element.querySelector('code'), element.parentElement]
  const classes = elements.map((other) => other?.className ?? '').join(' ')
  const language = /(?:language|lang|highlight-source)-([\w+#-]+)/.exec(classes)?.[1] ?? ''

  // The fence has to be longer than any backticks in the code.
  const backtickCounts = [...code.matchAll(/`+/g)].map((match) => match[0].length)
  const fence = '`'.repeat(Math.max(3, ...backtickCounts.map((count) => count + 1)))
  return `${fence}${language}\n${code}\n${fence}`
}

/** A nested list comes directly below the text. */
function joinItemBlocks(blocks: string[]) {
  let text = blocks[0]!
  for (const block of blocks.slice(1)) {
    const isInnerList = /^(- |\d+\. )/.test(block)
    text += (isInnerList ? '\n' : '\n\n') + block
  }
  return text
}

function indentFollowingLines(text: string, indent: string) {
  const [firstLine, ...otherLines] = text.split('\n')
  return [firstLine, ...otherLines.map((line) => (line ? indent + line : line))].join('\n')
}

/** "[x] " or "[ ] " for a task, and nothing for an ordinary item. */
function getTaskMark(item: Element) {
  const checkbox = item.querySelector<HTMLInputElement>(CHECKBOX_SELECTOR)
  if (checkbox) return checkbox.checked ? '[x] ' : '[ ] '

  const ariaChecked = item.getAttribute('aria-checked')
  if (ariaChecked === null) return ''
  return ariaChecked === 'true' ? '[x] ' : '[ ] '
}

/**
 * The cells by row and column. A merged cell is at its first position, and the others are null.
 */
function createCellGrid(table: HTMLTableElement) {
  const rows = [...table.rows]
  const grid: (HTMLTableCellElement | null)[][] = rows.map(() => [])

  for (const [rowIndex, row] of rows.entries()) {
    let column = 0
    for (const cell of row.cells) {
      while (grid[rowIndex]![column] !== undefined) column++

      const lastRow = Math.min(rowIndex + Math.max(1, cell.rowSpan), rows.length)
      for (let coveredRow = rowIndex; coveredRow < lastRow; coveredRow++) {
        for (let coveredColumn = column; coveredColumn < column + cell.colSpan; coveredColumn++) {
          const isFirst = coveredRow === rowIndex && coveredColumn === column
          grid[coveredRow]![coveredColumn] = isFirst ? cell : null
        }
      }
    }
  }
  return grid
}

/**
 * Word exports lists as paragraphs, with the level in the style, as in "mso-list:l0 level2 lfo1",
 * and the number or bullet in the text. This converts them to real lists.
 */
function convertWordLists(body: HTMLElement) {
  /** The lists around the last paragraph, from the outer to the inner one. */
  let openLists: Element[] = []

  for (const paragraph of body.querySelectorAll('p[style*="mso-list"]')) {
    const level = Number(/level(\d)/.exec(paragraph.getAttribute('style')!)?.[1] ?? 0)
    if (level === 0) continue

    const marker = paragraph.querySelector('[style*="mso-list:ignore" i], [style*="mso-list: ignore" i]')
    const isNumber = /^\s*\w+[.)]/.test(marker?.textContent ?? '')
    const listTag = isNumber ? 'ol' : 'ul'
    marker?.remove()

    const continuesList = paragraph.previousElementSibling === openLists[0]
    openLists = continuesList ? openLists.slice(0, level) : []
    const hasOtherKind = openLists.length === level && !openLists.at(-1)!.matches(listTag)
    if (hasOtherKind) openLists.pop()

    while (openLists.length < level) {
      const list = document.createElement(listTag)
      const outerList = openLists.at(-1)
      if (outerList) {
        const outerItem = outerList.lastElementChild ?? outerList.appendChild(document.createElement('li'))
        outerItem.append(list)
      } else {
        paragraph.before(list)
      }
      openLists.push(list)
    }

    const item = openLists.at(-1)!.appendChild(document.createElement('li'))
    item.append(...paragraph.childNodes)
    paragraph.remove()
  }
}

// ---- text ----

function getInnerStyle(element: HTMLElement, outer: TextStyle): TextStyle {
  // The style attribute overrides the tag: Google Docs has a <b style="font-weight:normal"> around everything.
  const { fontWeight, fontStyle, textDecoration } = element.style

  let isBold = outer.isBold || element.matches('b, strong')
  if (fontWeight) isBold = fontWeight === 'bold' || Number(fontWeight) >= BOLD_WEIGHT

  let isItalic = outer.isItalic || element.matches('i, em')
  if (fontStyle) isItalic = fontStyle === 'italic'

  const isStruck = outer.isStruck || element.matches('s, del, strike') || textDecoration.includes('line-through')

  const address = element.matches('a') ? (element.getAttribute('href') ?? '') : ''
  const link = /^(https?:|mailto:|tel:)/i.test(address) ? address : outer.link

  return { isBold, isItalic, isStruck, link }
}

function readInlineCode(element: HTMLElement, style: TextStyle): TextRun[] {
  const code = element.textContent.trim()
  if (!code) return []

  const text = code.includes('`') ? `\`\` ${code} \`\`` : `\`${code}\``
  return [{ text, style, isMarkdown: true }]
}

function convertRunsToMarkdown(runs: TextRun[]) {
  const escapedRuns = runs.map((run) => (run.isMarkdown ? run : { ...run, text: escapeMarkdown(run.text) }))
  // Adjacent runs in the same style get one pair of marks, and those in the same link get one link.
  const markedRuns = joinNeighbours(escapedRuns, hasSameStyle).map(addMarks)
  const linkedRuns = joinNeighbours(markedRuns, hasSameLink).map(addLink)

  return linkedRuns
    .map((run) => run.text)
    .join('')
    .replace(/ {2,}/g, ' ')
    .replace(/ ?\n ?/g, '\n')
    .trim()
    .replace(/\n+/g, '\\\n') // a line break in markdown is a backslash at the end of the line
}

/** Escapes the characters that are markdown syntax at their position. */
function escapeMarkdown(text: string) {
  return text.replace(
    /[`*]|\\(?=[!-/:-@[-`{-~])|<(?=[a-z/!])|\[(?=[^\]]*\]\()|(?<![\p{L}\p{N}])_|_(?![\p{L}\p{N}])/giu,
    '\\$&',
  )
}

function joinNeighbours(runs: TextRun[], isSame: (a: TextStyle, b: TextStyle) => boolean) {
  const joined: TextRun[] = []
  for (const run of runs) {
    const last = joined.at(-1)
    if (last && isSame(last.style, run.style)) last.text += run.text
    else joined.push({ ...run })
  }
  return joined
}

function hasSameStyle(a: TextStyle, b: TextStyle) {
  return a.isBold === b.isBold && a.isItalic === b.isItalic && a.isStruck === b.isStruck && a.link === b.link
}

function hasSameLink(a: TextStyle, b: TextStyle) {
  return a.link === b.link
}

function addMarks(run: TextRun): TextRun {
  const marks: string[] = []
  if (run.style.isStruck) marks.push('~~')
  if (run.style.isBold) marks.push('**')
  if (run.style.isItalic) marks.push('*')
  return { ...run, text: wrapWords(run.text, marks.join(''), marks.reverse().join('')) }
}

function addLink(run: TextRun): TextRun {
  const { link } = run.style
  // An address that is its own text needs no link syntax.
  const isBareAddress = link.replace(/^mailto:|\/$/g, '') === run.text.trim().replace(/\\|\/$/g, '')
  if (!link || isBareAddress) return run
  return { ...run, text: wrapWords(run.text, '[', `](${toLinkAddress(link)})`) }
}

/** The outer spaces stay outside, because marks have to touch the words. */
function wrapWords(text: string, before: string, after: string) {
  const words = text.trim()
  if (!words) return text

  const start = text.indexOf(words)
  return text.slice(0, start) + before + words + after + text.slice(start + words.length)
}
