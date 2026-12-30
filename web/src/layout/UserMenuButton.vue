<script setup lang="ts">
import { Building2, LogOut, Monitor, Moon, Sun, User } from '@lucide/vue'
import { router } from '../router'
import { getPicture, me, signOut } from '../session'
import { isDark, theme } from '../theme'
import Avatar from '../ui/Avatar.vue'
import { type MenuItem, openMenu } from '../ui/open-menu'

function openUserMenu(event: MouseEvent) {
  const settingsItems: MenuItem[] = [
    { label: 'Account settings', icon: User, action: () => router.push('/account') },
  ]
  if (me.value?.user?.isAdmin) {
    settingsItems.push({ label: 'Organisation settings', icon: Building2, action: () => router.push('/organisation') })
  }

  const themeItems: MenuItem[] = [
    isDark.value
      ? { label: 'Light mode', icon: Sun, action: () => (theme.value = 'light') }
      : { label: 'Dark mode', icon: Moon, action: () => (theme.value = 'dark') },
  ]
  if (theme.value !== 'system') {
    themeItems.push({ label: 'Use system theme', icon: Monitor, action: () => (theme.value = 'system') })
  }

  const signOutItem = { label: 'Sign out', icon: LogOut, isDangerous: true, action: signOutAndLeave }
  const header = { title: me.value?.user?.name ?? '', text: me.value?.user?.email ?? '' }
  openMenu(event, [{ items: settingsItems }, { items: themeItems }, { items: [signOutItem] }], header)
}

async function signOutAndLeave() {
  await signOut()
  await router.push('/sign-in')
}
</script>

<template>
  <button class="person" title="Your account" aria-haspopup="menu" @click="openUserMenu">
    <Avatar :name="me?.user?.name ?? ''" :picture="getPicture(me?.user?.userId)" is-person colour="var(--accent)" />
  </button>
</template>

<style scoped>
.person { flex: none; padding: 2px; border-radius: 50%; }
.person:hover { box-shadow: 0 0 0 2px color-mix(in srgb, var(--accent) 30%, transparent); }

@media (pointer: coarse) {
  .person :deep(> *) { width: 2.125rem !important; height: 2.125rem !important; }
}
</style>
