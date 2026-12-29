import { createRouter, createWebHistory } from 'vue-router'
import { isLeavingThroughHistory, restoreScrollPosition, saveScrollPosition } from './scroll'
import { loadMe, me } from './session'

declare module 'vue-router' {
  interface RouteMeta {
    /** Works without signing in. */
    isPublic?: boolean
    isFullWindow?: boolean
    /** The title in the top bar. */
    title?: string
    /** Restores its scroll position itself, after loading. */
    restoresScroll?: boolean
  }
}

export const router = createRouter({
  history: createWebHistory(),
  routes: [
    { path: '/sign-in', component: () => import('./account/SignIn.vue'), meta: { isPublic: true } },
    {
      path: '/shared/:secret/:path(.*)?',
      component: () => import('./sharing/SharedScreen.vue'),
      props: ({ params }) => ({ secret: params.secret }),
      meta: { isPublic: true, restoresScroll: true },
    },
    { path: '/', component: () => import('./home/HomeScreen.vue') },
    { path: '/account', component: () => import('./account/AccountSettings.vue') },
    {
      path: '/organisation',
      component: () => import('./organisation/OrganisationSettings.vue'),
      beforeEnter: () => me.value?.user?.isAdmin || '/',
    },
    { path: '/teams/:team', component: () => import('./teams/TeamSettings.vue'), props: true },
    {
      path: '/s/:space',
      component: () => import('./space/SpaceScreen.vue'),
      props: true,
      children: [
        // The addresses of spaces and folders end in a slash.
        { path: '', redirect: (to) => `${to.path}/` },
        { path: '-/settings', component: () => import('./space/SpaceSettings.vue'), meta: { isFullWindow: true } },
        { path: '-/trash', component: () => import('./space/Trash.vue'), meta: { title: 'Trash' } },
        {
          path: ':path(.*)',
          component: () => import('./page/PageScreen.vue'),
          props: true,
          meta: { restoresScroll: true },
        },
      ],
    },
  ],
})

router.beforeEach(async (to, from) => {
  const isHistoryNavigation = isLeavingThroughHistory(from)
  if (!isHistoryNavigation) saveScrollPosition()
  // Phones animate a swipe back themselves, so app.css turns the app's animation off.
  document.documentElement.classList.toggle('history-navigation', isHistoryNavigation)

  if (!me.value) await loadMe()
  if (!me.value?.user && !to.meta.isPublic) return { path: '/sign-in', query: { next: to.fullPath } }
})

router.afterEach((to, from) => {
  if (to.path !== from.path && !to.meta.restoresScroll) void restoreScrollPosition()
})
