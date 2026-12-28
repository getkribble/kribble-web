import { deepEqual, doesNotMatch } from 'node:assert/strict'
import { test } from 'node:test'
import { toNav, toSidebar } from './menus.ts'

test('menus for VitePress', () => {
  deepEqual(toNav([{ text: 'Quests', link: '/quests/a', section: '/quests/' }]), [
    { text: 'Quests', link: '/quests/a', activeMatch: '^/quests/' },
  ])
  deepEqual(toSidebar([{ text: 'Guides', items: [{ text: 'Q & A', link: '/guides/q-a' }] }]), [
    {
      text: 'Guides',
      link: undefined,
      collapsed: false,
      items: [{ text: 'Q &amp; A', link: '/guides/q-a', items: undefined, collapsed: undefined }],
    },
  ])
})

test('titles can’t bring HTML into the menus', () => {
  const item = { text: '<img src=x onerror=evil()>', link: '/' }
  doesNotMatch(JSON.stringify([toNav([item]), toSidebar([item])]), /<img/)
})
