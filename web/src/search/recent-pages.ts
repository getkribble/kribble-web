import { ref } from 'vue'

export interface RecentPage {
  space: string
  path: string
  title: string
}

const STORAGE_KEY = 'recent'
const MAX_PAGES = 5

export const recentPages = ref(JSON.parse(localStorage.getItem(STORAGE_KEY) ?? '[]') as RecentPage[])

export function addRecentPage(page: RecentPage) {
  const index = recentPages.value.findIndex((other) => other.space === page.space && other.path === page.path)
  if (index >= 0) {
    // Keeps its position, so that the list doesn't jump on every click.
    recentPages.value[index] = page
  } else {
    recentPages.value = [page, ...recentPages.value].slice(0, MAX_PAGES)
  }
  storeRecentPages()
}

export function removeRecentPage(space: string, path: string) {
  recentPages.value = recentPages.value.filter((page) => page.space !== space || page.path !== path)
  storeRecentPages()
}

function storeRecentPages() {
  localStorage.setItem(STORAGE_KEY, JSON.stringify(recentPages.value))
}
