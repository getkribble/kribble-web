import '@fontsource-variable/fraunces/full.css'
import '@fontsource-variable/fraunces/full-italic.css'
import '@fontsource-variable/inter'
import '@fontsource-variable/jetbrains-mono'
import '@kribble/engine/page-ui/page.css'
import '@kribble/engine/page-ui/landing.css'
import '@kribble/blocks/page-ui/blocks.css'
import { findClickedPicture, handleBlockClick, handleCopyClick, openFullScreen } from '@kribble/engine/page-ui'
import type { Theme } from 'vitepress'
import DefaultTheme from 'vitepress/theme'
import './site.css' // last, to override VitePress
import SiteLayout from './SiteLayout.vue'

// Globs, because these files are optional. The first one adds the styles.
import.meta.glob('@custom/*.css', { eager: true })
const customThemes = import.meta.glob<{ default: Theme }>('@custom/theme.ts', { eager: true })
const customTheme = Object.values(customThemes)[0]?.default

export default {
  extends: DefaultTheme,
  Layout: SiteLayout,
  ...customTheme,
  enhanceApp(context) {
    if (!import.meta.env.SSR) addEventListener('click', handlePageClick)
    return customTheme?.enhanceApp?.(context)
  },
} satisfies Theme

function handlePageClick(event: MouseEvent) {
  if (handleBlockClick(event, document)) return
  void handleCopyClick(event)
  const picture = findClickedPicture(event)
  if (picture) openFullScreen(picture)
}
