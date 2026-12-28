import type { DocsPage } from './docs-site'

export interface SearchResult {
  page: DocsPage
  /** The paragraph with the most search words. */
  excerpt: string
}

const MAX_EXCERPT_LENGTH = 300

/** The best results come first. Pages with every word come before all others. */
export function searchDocs(pages: DocsPage[], query: string, limit: number): SearchResult[] {
  const words = query.toLowerCase().match(/[\p{L}\p{N}_]+/gu) ?? []
  const results = pages.map((page) => {
    const scores = words.map((word) => scoreWord(page, word))
    return {
      page,
      foundWords: scores.filter((score) => score > 0).length,
      score: scores.reduce((sum, score) => sum + score, 0),
    }
  })
  return results
    .filter(({ score }) => score > 0)
    .sort((a, b) => b.foundWords - a.foundWords || b.score - a.score)
    .slice(0, limit)
    .map(({ page }) => ({ page, excerpt: getExcerpt(page.text, words) }))
}

function scoreWord({ title, description, section, text }: DocsPage, word: string) {
  const headings = text.match(/^#+ .*/gm) ?? []
  const inTitle = includesWord(title, word) ? 12 : 0
  const inDescription = includesWord([description, ...section].join(' '), word) ? 4 : 0
  const inHeadings = 3 * Math.min(headings.filter((heading) => includesWord(heading, word)).length, 3)
  const inText = Math.min(text.toLowerCase().split(word).length - 1, 5)
  return inTitle + inDescription + inHeadings + inText
}

function getExcerpt(text: string, words: string[]) {
  let excerpt = ''
  let mostWords = 0
  for (const paragraph of text.split(/\n\s*\n/)) {
    const count = words.filter((word) => includesWord(paragraph, word)).length
    if (count <= mostWords) continue
    excerpt = paragraph
    mostWords = count
  }
  excerpt = excerpt.replace(/\s+/g, ' ').trim()
  return excerpt.length > MAX_EXCERPT_LENGTH ? excerpt.slice(0, MAX_EXCERPT_LENGTH) + '…' : excerpt
}

/** `word` must be lowercase. */
function includesWord(text: string, word: string) {
  return text.toLowerCase().includes(word)
}
