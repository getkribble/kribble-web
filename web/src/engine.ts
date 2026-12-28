import { BLOCKS } from '@kribble/blocks'
import {
  addBlocks,
  getPageAddress,
  getPageInfo as getInfo,
  getProblems,
  mergeSegments,
  type Page,
  parsePage,
  renderHtml as render,
  withSetting,
} from '@kribble/engine'

export {
  addBlocks,
  type BlockDefinition,
  type CodeColour,
  diffLines,
  findColouredCode,
  findFolderPage,
  getCodeColours,
  getSyntaxRanges,
  hasLoadedCodeLanguages,
  isDrawing,
  isFolderPage,
  loadCodeLanguages,
  type LineChange,
  loadLanguages,
  type MergeSegment,
  type Page,
  type PageHeading,
  parsePage,
  renderColouredCode,
  type SyntaxRange,
} from '@kribble/engine'

addBlocks(BLOCKS)

/** The location of a page, and the prefixes of addresses in its HTML. */
export interface PageLocation {
  path: string
  /** The prefix of links to other pages. */
  pagesAddress: string
  /** The prefix of files, such as pictures. */
  filesAddress: string
}

export interface MergeTexts {
  base: string
  mine: string
  theirs: string
}

/** Returns the HTML and the info. Cheaper than two calls. */
export function renderPage(text: string, location: PageLocation) {
  const page = parsePage(text)
  return { html: toHtml(page, location), info: getInfo(page, location.path) }
}

export function renderHtml(text: string, location: PageLocation) {
  return toHtml(parsePage(text), location)
}

function toHtml(page: Page, { path, pagesAddress, filesAddress }: PageLocation) {
  return render(page, {
    path,
    getPageAddress: (path) => pagesAddress + getPageAddress(path),
    getFileAddress: (path) => filesAddress + path,
    hasLineMarks: true,
  })
}

export function getPageInfo(text: string, path: string) {
  return getInfo(parsePage(text), path)
}

/** Slow, because it draws the diagrams. */
export function getPageProblems(text: string) {
  return getProblems(parsePage(text))
}

/** `setting` is at the top of the page, such as its order. */
export function setPageSetting(text: string, setting: string, value: string | number) {
  return withSetting(text, setting, String(value))
}

/** A conflict is where both sides changed the same lines. */
export function mergeTexts({ base, mine, theirs }: MergeTexts) {
  return mergeSegments(base, mine, theirs)
}
