import { fetchFromServer } from '../fetch-from-server'
import { type DocsManifest, MANIFEST_FILE, PAGE_MARKER } from '@kribble/engine/site'

export interface DocsPage {
  title: string
  description: string
  /** The folders it is in. */
  section: string[]
  /** The markdown file in the site, such as guides/setup.md. */
  path: string
  /** The address in the site, such as guides/setup. */
  url: string
  /** Such as hu. Empty for the main language. */
  language: string
  text: string
}

export interface DocsSite {
  title: string
  description: string
  /** Without the main one. */
  otherLanguages: string[]
  pages: DocsPage[]
}

/** `address` ends in a slash. */
export async function fetchDocsSite(address: string): Promise<DocsSite> {
  const manifest = JSON.parse(await fetchText(address, MANIFEST_FILE)) as DocsManifest
  const files = await Promise.all(manifest.variants.map(({ llmsFull }) => fetchText(address, llmsFull)))
  const texts = new Map(files.flatMap(splitIntoPages))
  return {
    title: manifest.title,
    description: manifest.description ?? '',
    otherLanguages: manifest.variants.flatMap(({ lang }) => lang ?? []),
    pages: manifest.pages.map(({ title, description = '', section = [], md, url, lang = '' }) => {
      return { title, description, section, path: md, url, language: lang, text: texts.get(md) ?? '' }
    }),
  }
}

async function fetchText(address: string, path: string) {
  const response = await fetchFromServer(new URL(path, address), { signal: AbortSignal.timeout(20_000) })
  if (response.ok) return response.text()
  throw new Error(`there are no public docs at ${address} (${path}: ${response.status} ${response.statusText})`)
}

function splitIntoPages(file: string): [path: string, text: string][] {
  const [, ...parts] = file.split(PAGE_MARKER)
  const pages: [string, string][] = []
  for (let i = 0; i < parts.length; i += 2) pages.push([parts[i]!, parts[i + 1]!.trim()])
  return pages
}
