import { onScopeDispose, ref } from 'vue'
import type { LandingCard, LandingPage, NavItem, Site, SiteSettings } from '../api'
import { formatTimeAgo } from '../format'
import type { SpaceState } from '../space/space'
import { showError, showMessage } from '../ui/messages'

const POLL_INTERVAL_MS = 1000

/** Polls while a site is being built, until the component is unmounted. */
export function useSites(space: SpaceState) {
  const sites = ref<Site[]>([])
  const canPublish = ref(false)
  /** The publish targets besides this server. */
  const targets = ref<string[]>([])
  const generators = ref<string[]>([])

  async function loadSites() {
    if (!space.canWrite.value) return
    const list = await space.api.getSites()
    for (const site of list.sites) {
      const wasBuilding = sites.value.some((other) => other.id === site.id && isBuilding(other))
      if (wasBuilding && !isBuilding(site)) reportBuild(site)
    }
    sites.value = list.sites
    canPublish.value = list.isAvailable
    targets.value = list.targets
    generators.value = list.generators
  }

  const pollTimer = setInterval(() => {
    if (sites.value.some(isBuilding)) loadSites().catch(showError)
  }, POLL_INTERVAL_MS)
  onScopeDispose(() => clearInterval(pollTimer))

  return { sites, canPublish, targets, generators, loadSites }
}

export function isBuilding(site: Site) {
  return site.status === 'waiting' || site.status === 'building'
}

function reportBuild(site: Site) {
  if (site.status === 'failed') showError(`${site.settings.title} couldn’t be built.`)
  else showMessage(`${site.settings.title} is published.`)
}

export function describeSiteStatus(site: Site) {
  const hasEarlierBuild = site.build > 0

  if (isBuilding(site)) {
    const progress = site.status === 'waiting' ? 'Queued' : 'Building'
    const consequence = hasEarlierBuild
      ? 'The previous version stays online until then.'
      : 'The site will be available when the build is done.'
    return `${progress}… ${consequence}`
  }
  if (site.status === 'failed') {
    return hasEarlierBuild ? 'Build failed. The previous version is still online.' : 'Build failed.'
  }
  return site.builtAt ? `Published ${formatTimeAgo(site.builtAt)}` : 'Not published yet'
}

// ---- how a site looks ----

/** The look of a site in its form: with all defaults, and the links as lines of text. */
export interface SiteLook {
  logo: string
  colour: string
  background: string
  darkBackground: string
  headingFont: string
  socialLinks: string
  footer: string
}

/** The same colours as in generators/vitepress/.vitepress/theme/site.css. */
export const DEFAULT_LOOK: SiteLook = {
  logo: '',
  colour: '#d97706',
  background: '#ffffff',
  darkBackground: '#1a1c22',
  headingFont: '',
  socialLinks: '',
  footer: '',
}

export function toSiteLook(settings: Partial<SiteSettings>): SiteLook {
  return {
    logo: settings.logo ?? DEFAULT_LOOK.logo,
    // The colour can also be empty.
    colour: settings.colour || DEFAULT_LOOK.colour,
    background: settings.background || DEFAULT_LOOK.background,
    darkBackground: settings.darkBackground || DEFAULT_LOOK.darkBackground,
    headingFont: settings.headingFont ?? DEFAULT_LOOK.headingFont,
    socialLinks: (settings.socialLinks ?? []).join('\n'),
    footer: settings.footer ?? DEFAULT_LOOK.footer,
  }
}

/** Leaves out the defaults, so that a site follows later changes to them. */
export function toLookSettings(look: SiteLook): Partial<SiteSettings> {
  const isUsual = (setting: 'colour' | 'background' | 'darkBackground') => look[setting] === DEFAULT_LOOK[setting]

  return {
    logo: look.logo || undefined,
    colour: isUsual('colour') ? undefined : look.colour,
    background: isUsual('background') ? undefined : look.background,
    darkBackground: isUsual('darkBackground') ? undefined : look.darkBackground,
    headingFont: look.headingFont || undefined,
    socialLinks: look.socialLinks.split('\n').map((line) => line.trim()).filter((line) => line !== ''),
    footer: look.footer.trim() || undefined,
  }
}

// ---- where a site leads to ----

/** `path` is relative to the top of the site. */
export interface SiteFolder {
  path: string
  title: string
}

/** A folder or a link in the form. Either `folder` or `link` is empty. Only cards have a description and a picture. */
export interface LinkEntry {
  isFolder: boolean
  folder: string
  link: string
  text: string
  description: string
  picture: string
}

export function createFolderEntry(path: string): LinkEntry {
  return { isFolder: true, folder: path, link: '', text: '', description: '', picture: '' }
}

export function createLinkEntry(): LinkEntry {
  return { isFolder: false, folder: '', link: '', text: '', description: '', picture: '' }
}

export function toLinkEntry(item: LandingCard): LinkEntry {
  return {
    isFolder: !!item.folder,
    folder: item.folder ?? '',
    link: item.link ?? '',
    text: item.text ?? '',
    description: item.description ?? '',
    picture: item.picture ?? '',
  }
}

export function toNavItem(entry: LinkEntry): NavItem {
  const text = entry.text.trim()
  // Without a text, a folder shows its own title.
  if (entry.isFolder) return { folder: entry.folder, text: text || undefined }
  return { link: entry.link.trim(), text }
}

// ---- the landing page ----

/** The landing page in the form. Its content is kept while it is off, until the form closes. */
export interface LandingForm {
  isOn: boolean
  title: string
  text: string
  picture: string
  buttons: LinkEntry[]
  cards: LinkEntry[]
}

export function toLandingForm(landing: LandingPage | null | undefined): LandingForm {
  return {
    isOn: !!landing,
    title: landing?.title ?? '',
    text: landing?.text ?? '',
    picture: landing?.picture ?? '',
    buttons: (landing?.buttons ?? []).map(toLinkEntry),
    cards: (landing?.cards ?? []).map(toLinkEntry),
  }
}

export function toLandingPage(form: LandingForm): LandingPage | undefined {
  if (!form.isOn) return undefined

  return {
    title: form.title.trim() || undefined,
    text: form.text.trim() || undefined,
    picture: form.picture || undefined,
    buttons: form.buttons.map(toNavItem),
    cards: form.cards.map((card) => ({
      ...toNavItem(card),
      description: card.description.trim() || undefined,
      picture: card.picture || undefined,
    })),
  }
}
