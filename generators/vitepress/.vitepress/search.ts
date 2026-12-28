import type { MarkdownEnv, MarkdownRenderer } from 'vitepress'

/** All headings but the title, which has no id. */
const SECTION_HEADING = /<h([1-6])( id=".*?)<\/h\1>/g

/**
 * What the search indexes. Each result shows its location, such as "Quests / Rewards > Syntax". VitePress
 * derives that from the heading levels, so all headings go one level below the title.
 */
export function renderForSearch(source: string, env: MarkdownEnv, markdown: MarkdownRenderer): string {
  const html = markdown.render(source, env)
  const { search, trail = [] } = env.frontmatter as { search: boolean; trail?: string[] }
  if (!search) return ''

  const place = trail.map((title) => `${markdown.utils.escapeHtml(title)} / `).join('')
  return html
    .replace(SECTION_HEADING, (_, level: string, rest: string) => {
      const newLevel = Number(level) + 1
      return `<h${newLevel}${rest}</h${newLevel}>`
    })
    .replace('<h1>', `<h1>${place}`)
}
