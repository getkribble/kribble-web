// build.mjs sets the paths of the content.
import type { ContentLanguage, SiteContent } from '@kribble/engine/site'
import { existsSync, readFileSync, realpathSync } from 'node:fs'
import { join, posix, resolve } from 'node:path'
import {
  type DefaultTheme, defineConfig, type HeadConfig, type LocaleConfig, type PageData, type UserConfig,
} from 'vitepress'
import { toNav, toSidebar } from './menus'
import { renderForSearch } from './search'
import { findSocialIcon } from './social-icons'

const generatorFolder = resolve(import.meta.dirname, '..')
/** The packages with the styles of pages. Vite serves linked folders with --dev only when they are allowed. */
const packages = ['engine', 'blocks'].map((name) => realpathSync(join(generatorFolder, 'node_modules/@kribble', name)))
const contentFolder = process.env.SITE_CONTENT!
const workFolder = process.env.SITE_WORK!

const site = JSON.parse(readFileSync(join(contentFolder, 'content.json'), 'utf8')) as SiteContent
const hasLanguages = site.languages.length > 1
const addedBlocks = site.addedBlocks ?? []

/** The site's own theme. A server leaves it out, so only local builds have it. */
function findCustomFolder(): string {
  const customFolder = join(workFolder, 'custom')
  return existsSync(customFolder) ? customFolder : join(import.meta.dirname, 'no-custom')
}

async function readCustomConfig(): Promise<UserConfig> {
  const configFile = join(customFolder, 'config.ts')
  if (!existsSync(configFile)) return {}

  const module = (await import(`file://${configFile}`)) as { default: UserConfig }
  return module.default
}

function buildMenus(language: ContentLanguage): DefaultTheme.Config {
  const sidebar = Object.entries(language.side).map(([folder, items]) => [folder, toSidebar(items)])
  return { nav: toNav(language.top), sidebar: Object.fromEntries(sidebar) }
}

function buildLocales(): LocaleConfig<DefaultTheme.Config> {
  const locales: LocaleConfig<DefaultTheme.Config> = {}
  for (const language of site.languages) {
    const { folder, name } = language
    locales[folder || 'root'] = { label: name, lang: folder || 'en', themeConfig: buildMenus(language) }
  }
  return locales
}

function buildSiteStyle(): string {
  const variables = {
    '--site-colour': site.colour,
    '--site-background': site.background,
    '--site-dark-background': site.darkBackground,
    '--site-heading-font': site.headingFont === 'sans' ? 'var(--vp-font-family-base)' : undefined,
  }
  const lines = Object.entries(variables).filter(([, value]) => value).map(([name, value]) => `${name}:${value}`)
  return `:root{${lines.join(';')}}`
}

function buildHead(): HeadConfig[] {
  // Without a logo there is no icon, and "data:," keeps browsers from requesting one.
  const iconAddress = site.logo ? withBase(site.logo) : 'data:,'
  return [
    ['link', { rel: 'icon', href: iconAddress }],
    ['style', {}, buildSiteStyle()],
    ...addedBlocks.filter(({ styles }) => styles).map(({ styles }): HeadConfig => {
      return ['link', { rel: 'stylesheet', href: withBase(styles!) }]
    }),
  ]
}

function withBase(path: string): string {
  return posix.join(site.base, path)
}

/** The metadata for search engines and link previews. */
function buildPageHead(page: PageData): HeadConfig[] {
  const isHomePage = page.relativePath === 'index.md'
  const head: HeadConfig[] = [
    // Without this one VitePress writes its own, and doesn't escape the text.
    ['meta', { name: 'description', content: page.description || site.description || '' }],
    ['meta', { property: 'og:site_name', content: site.title }],
    ['meta', { property: 'og:type', content: isHomePage ? 'website' : 'article' }],
    ['meta', { property: 'og:title', content: page.title }],
    ['meta', { property: 'og:description', content: page.description }],
  ]

  // The rest needs absolute addresses.
  const picture = page.frontmatter.picture as string | undefined
  if (!site.origin || !picture) return head
  const address = page.relativePath.replace(/(^|\/)index\.md$/, '$1').replace(/\.md$/, '')
  head.push(
    ['link', { rel: 'canonical', href: site.origin + withBase(address) }],
    ['meta', { property: 'og:url', content: site.origin + withBase(address) }],
    ['meta', { property: 'og:image', content: site.origin + withBase(picture) }],
    ['meta', { name: 'twitter:card', content: 'summary_large_image' }],
  )
  return head
}

const customFolder = findCustomFolder()

export default defineConfig({
  extends: await readCustomConfig(),
  title: site.title,
  description: site.description,
  base: site.base,
  cleanUrls: true, // as in content.json, without .html
  srcDir: join(workFolder, 'pages'),
  cacheDir: join(workFolder, 'cache'),
  ...(hasLanguages ? { locales: buildLocales() } : {}),
  head: buildHead(),
  transformHead: ({ pageData }) => buildPageHead(pageData),
  themeConfig: {
    logo: site.logo,
    ...(hasLanguages ? {} : buildMenus(site.languages[0]!)),
    // Many pages use # for sections. The title itself isn't in the list.
    outline: [1, 3],
    socialLinks: site.socialLinks?.map((link) => ({ icon: findSocialIcon(link), link })),
    search: { provider: 'local', options: { detailedView: true, _render: renderForSearch } },
    // Custom settings for theme/SiteLayout.vue.
    siteFooter: site.footer,
    blockBehaviours: addedBlocks.map(({ behaviour }) => behaviour).filter((address) => address !== undefined).map(withBase),
  } as DefaultTheme.Config,
  vite: {
    publicDir: join(contentFolder, 'public'),
    resolve: { alias: { '@custom': customFolder } },
    server: { fs: { allow: [generatorFolder, contentFolder, ...packages] } },
  },
  // Addresses in pages are final. Vite must not resolve them as files.
  vue: { template: { transformAssetUrls: false } },
})
