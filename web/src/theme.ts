import { ref, watchEffect } from 'vue'

type Theme = 'light' | 'dark' | 'system'

const STORAGE_KEY = 'theme'

const darkModeQuery = matchMedia('(prefers-color-scheme: dark)')
const isSystemDark = ref(darkModeQuery.matches)
darkModeQuery.addEventListener('change', () => (isSystemDark.value = darkModeQuery.matches))

export const theme = ref((localStorage.getItem(STORAGE_KEY) ?? 'system') as Theme)
export const isDark = ref(false)

/** Applies the theme now and on every change. */
export function applyTheme() {
  watchEffect(() => {
    isDark.value = theme.value === 'dark' || (theme.value === 'system' && isSystemDark.value)
    document.documentElement.classList.toggle('dark', isDark.value)

    // The colour of the title bar of the installed web app.
    const background = getComputedStyle(document.documentElement).getPropertyValue('--paper').trim()
    document.querySelector<HTMLMetaElement>('meta[name=theme-color]')!.content = background

    localStorage.setItem(STORAGE_KEY, theme.value)
  })
}
