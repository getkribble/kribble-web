import { computed, shallowRef } from 'vue'
import { api, type Me } from './api'

export const me = shallowRef<Me | null>(null)

/** The product name until the organisation has one. */
export const organisationName = computed(() => me.value?.organisation.name || (me.value?.product ?? ''))

const pictures = shallowRef<Record<string, string>>({})

export function getPicture(userId: string | null | undefined) {
  return userId ? pictures.value[userId] : undefined
}

export async function loadMe() {
  me.value = await api.getMe()
  if (me.value.user) void loadPictures()
}

async function loadPictures() {
  try {
    pictures.value = await api.getPictures()
  } catch {
    // Avatars then show the first letter of the name.
  }
}

export async function signOut() {
  await api.signOut()
  await loadMe()
}
