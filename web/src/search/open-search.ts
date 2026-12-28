import { ref } from 'vue'

/** Opens the only SearchBox.vue, which is in App.vue. */
export const isSearchOpen = ref(false)

export function openSearch() {
  isSearchOpen.value = true
}
