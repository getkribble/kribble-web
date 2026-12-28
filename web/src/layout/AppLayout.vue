<script setup lang="ts">
// Pages add their own buttons to the top bar with a <Teleport> to #bar-actions.
import { ArrowLeft, ArrowRight, ChevronRight, LogOut, Menu as MenuIcon, Monitor, Moon, Sun, User } from '@lucide/vue'
import { onBeforeUnmount } from 'vue'
import { router } from '../router'
import { isLeavingThroughHistory } from '../scroll'
import { getPicture, me, signOut } from '../session'
import { isDark, theme } from '../theme'
import Avatar from '../ui/Avatar.vue'
import { type MenuItem, openMenu } from '../ui/open-menu'
import { isNarrowScreen, isSidebarOpen, toggleSidebar } from './sidebar-state'
import Sidebar from './Sidebar.vue'

export interface Crumb {
  text: string
  /** Undefined for the open page. */
  address?: string
}

defineProps<{ crumbs: Crumb[] }>()


// ---- closing the sidebar on a narrow screen ----

let sidebarClosed = Promise.resolve()
let markSidebarClosed = () => {}

function closeSidebar() {
  if (isSidebarOpen.value) {
    // Resolved by the <Transition> of the sidebar, when the sidebar is off the screen.
    sidebarClosed = new Promise((resolve) => (markSidebarClosed = resolve))
  }
  isSidebarOpen.value = false
}

/**
 * On a narrow screen a page replaces the sidebar. A space or folder, whose address ends in a slash,
 * only opens inside of the sidebar.
 */
function closesSidebar(path: string) {
  const isFolder = path !== '/' && path.endsWith('/')
  return isNarrowScreen() && !isFolder
}

// The sidebar closes before the address changes, because phones take their screenshot for the
// swipe back at that moment.
const removeGuard = router.beforeEach(async (to, from) => {
  if (!closesSidebar(to.path)) return
  closeSidebar()
  if (!isLeavingThroughHistory(from)) await sidebarClosed
})
onBeforeUnmount(removeGuard)

/** For a tap on the open page, which doesn't change the address. */
function onSidebarClick(event: MouseEvent) {
  const link = (event.target as HTMLElement).closest('a')
  if (link && closesSidebar(link.pathname)) closeSidebar()
}

// ---- the menu of the user ----

function openUserMenu(event: MouseEvent) {
  const themeItems: MenuItem[] = [
    isDark.value
      ? { label: 'Light mode', icon: Sun, action: () => (theme.value = 'light') }
      : { label: 'Dark mode', icon: Moon, action: () => (theme.value = 'dark') },
  ]
  if (theme.value !== 'system') {
    themeItems.push({ label: 'Use system theme', icon: Monitor, action: () => (theme.value = 'system') })
  }

  const groups: MenuItem[][] = [
    [{ label: 'Account settings', icon: User, action: () => router.push('/account') }, ...themeItems],
    [{ label: 'Sign out', icon: LogOut, isDangerous: true, action: signOutAndLeave }],
  ]
  openMenu(event, groups, { title: me.value?.user?.name ?? '', text: me.value?.user?.email ?? '' })
}

async function signOutAndLeave() {
  await signOut()
  await router.push('/sign-in')
}
</script>

<template>
  <div class="layout" :class="{ 'sidebar-open': isSidebarOpen }">
    <Transition name="slide" @after-leave="markSidebarClosed" @leave-cancelled="markSidebarClosed">
      <Sidebar v-if="isSidebarOpen" class="sidebar" @click="onSidebarClick" />
    </Transition>
    <Transition name="fade">
      <div v-if="isSidebarOpen" class="shade" @click="toggleSidebar" />
    </Transition>

    <div class="content">
      <header class="bar">
        <button class="bare square" title="Show or hide the sidebar" @click="toggleSidebar">
          <MenuIcon class="icon" />
        </button>
        <span class="arrows wide-only">
          <button class="bare square" title="Back" @click="router.back()"><ArrowLeft class="icon" /></button>
          <button class="bare square" title="Forward" @click="router.forward()"><ArrowRight class="icon" /></button>
        </span>

        <nav class="crumbs" aria-label="Where you are">
          <template v-for="(crumb, i) in crumbs" :key="i">
            <ChevronRight v-if="i > 0" class="icon small" />
            <RouterLink v-if="crumb.address" :to="crumb.address" class="truncate" :title="crumb.text">{{ crumb.text }}</RouterLink>
            <span v-else class="truncate" :title="crumb.text">{{ crumb.text }}</span>
          </template>
        </nav>

        <span class="grow" />
        <div id="bar-actions" />
        <button class="person" title="Your account" aria-haspopup="menu" @click="openUserMenu">
          <Avatar
            :name="me?.user?.name ?? ''"
            :picture="getPicture(me?.user?.userId)"
            is-person
            colour="var(--accent)"
          />
        </button>
        <span class="progress" />
      </header>
      <main><slot /></main>
    </div>
  </div>
</template>

<style scoped>
.layout { min-height: 100dvh; }

.sidebar {
  position: fixed;
  z-index: 4;
  inset: 0 auto 0 0;
  width: 260px;
}

.layout.sidebar-open .content { margin-left: 260px; }
.shade { display: none; }

.bar {
  position: sticky;
  z-index: 3;
  top: 0;
  display: flex;
  align-items: center;
  gap: 0.75rem;
  height: var(--bar);
  padding: 0 1rem;
  border-bottom: 1px solid var(--line);
  background: color-mix(in srgb, var(--paper) 88%, transparent);
  backdrop-filter: blur(12px);
}

.arrows { display: flex; }

.crumbs {
  display: flex;
  align-items: center;
  gap: 0.125rem;
  min-width: 0;
  font-size: 13px;
  color: var(--text-soft);
}

.crumbs > .icon { color: var(--text-faint); opacity: 0.7; }
.crumbs > .truncate { max-width: 12rem; padding: 0.125rem 0.375rem; border-radius: 0.375rem; }
.crumbs > a:hover { background: var(--hover); color: var(--text); }
.crumbs > .truncate:last-child { font-weight: 500; color: var(--text); }
#bar-actions { display: flex; align-items: center; min-width: 0; }
.person { flex: none; padding: 2px; border-radius: 50%; }
.person:hover { box-shadow: 0 0 0 2px color-mix(in srgb, var(--accent) 30%, transparent); }

/* The scroll progress, in browsers that support it without a script. */
.progress { display: none; }

@supports (animation-timeline: scroll()) {
  .progress {
    position: absolute;
    display: block;
    inset: auto 0 -1px 0;
    height: 2px;
    background: var(--accent);
    transform: scaleX(0);
    transform-origin: 0 0;
    animation: progress linear;
    animation-timeline: scroll(root);
  }
}

@keyframes progress {
  from { transform: scaleX(0); }
  to { transform: scaleX(1); }
}

@media (max-width: 820px) {
  .layout.sidebar-open .content { margin-left: 0; }
  .sidebar { z-index: 6; width: min(86vw, 340px); box-shadow: var(--shadow); }

  .shade {
    display: block;
    position: fixed;
    z-index: 5;
    inset: 0;
    background: rgb(28 25 23 / 0.24);
  }

  /* On a wide screen the sidebar opens at once, because the page moves aside for it. */
  .slide-enter-active { transition: transform 0.24s cubic-bezier(0.2, 0.8, 0.2, 1); }
  .slide-leave-active { transition: transform 0.14s ease-in; pointer-events: none; }
  .slide-enter-from, .slide-leave-to { transform: translateX(-105%); }
  .fade-enter-active { transition: opacity 0.2s; }
  .fade-leave-active { transition: opacity 0.12s; pointer-events: none; }
  .fade-enter-from, .fade-leave-to { opacity: 0; }
  .bar { gap: 0.25rem; padding: 0 0.5rem; }

  #bar-actions { flex: none; }
  .crumbs > :not(:last-child) { display: none; }
  .crumbs > .truncate { max-width: none; }

  /* The title needs the space beside the buttons of a page. The sidebar has a link to the account. */
  #bar-actions:not(:empty) + .person { display: none; }
}

@media (pointer: coarse) {
  .crumbs { font-size: 16px; }
  .person :deep(> *) { width: 2.125rem !important; height: 2.125rem !important; }
}
</style>
