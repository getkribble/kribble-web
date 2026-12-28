import type { SidebarItem, TopMenuItem } from '@kribble/engine/site'
import type { DefaultTheme } from 'vitepress'

export function toNav(items: TopMenuItem[]): DefaultTheme.NavItemWithLink[] {
  return items.map((item) => ({
    text: escapeHTML(item.text),
    link: item.link,
    // A regular expression for the addresses where the item is active.
    activeMatch: item.section && `^${item.section.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')}`,
  }))
}

export function toSidebar(items: SidebarItem[]): DefaultTheme.SidebarItem[] {
  return items.map((item) => ({
    text: escapeHTML(item.text),
    link: item.link,
    items: item.items && toSidebar(item.items),
    collapsed: item.items && false, // open, but can be folded
  }))
}

/** VitePress renders the texts of menus as HTML, and these are user input. */
function escapeHTML(text: string) {
  return text.replaceAll('&', '&amp;').replaceAll('<', '&lt;').replaceAll('>', '&gt;').replaceAll('"', '&quot;')
}
