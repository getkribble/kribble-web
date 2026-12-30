<script setup lang="ts">
// The menu of open-menu.ts. App.vue has the only one.
import { Check } from '@lucide/vue'
import { computed, nextTick, ref, useTemplateRef, watch } from 'vue'
import { type MenuItem, menuRequest } from './open-menu'

const MARGIN = 8

const popover = useTemplateRef<HTMLElement>('popover')
const position = ref({ left: '0', top: '0' })
let previousFocus: HTMLElement | null = null

/** An open dialog blocks everything outside of it, so its menus are inside. */
const container = computed(() => menuRequest.value?.opener.closest('dialog') ?? document.body)

watch(menuRequest, async (request) => {
  if (!request) return
  previousFocus = document.activeElement as HTMLElement | null
  await nextTick()
  const element = popover.value
  if (!element) return

  element.showPopover()
  const { x, y, corner } = request.position
  const left = corner === 'right' ? x - element.offsetWidth : x
  position.value = {
    left: `${keepInWindow(left, element.offsetWidth, innerWidth)}px`,
    top: `${keepInWindow(y, element.offsetHeight, innerHeight)}px`,
  }
  const chosen = element.querySelector<HTMLElement>('[aria-checked=true]')
  const first = element.querySelector('button')
  const focused = chosen ?? first
  focused?.focus()
})

function keepInWindow(start: number, size: number, windowSize: number) {
  return Math.max(MARGIN, Math.min(start, windowSize - size - MARGIN))
}

/** Returns what the action returns, so that Vue handles the error of an async action. */
function choose(item: MenuItem) {
  popover.value?.hidePopover()
  return item.action()
}

function onToggle(event: Event) {
  const isClosed = (event as ToggleEvent).newState === 'closed'
  if (!isClosed) return
  menuRequest.value = null
  previousFocus?.focus()
}

// ---- the keyboard ----

function moveFocus(event: KeyboardEvent, step: 1 | -1) {
  const buttons = getButtons()
  const index = buttons.indexOf(event.target as HTMLButtonElement)
  buttons[(index + step + buttons.length) % buttons.length]?.focus()
}

/** A letter moves to the next item that starts with it. */
function onKeydown(event: KeyboardEvent) {
  const isLetter = event.key.length === 1 && event.key !== ' ' && !event.ctrlKey && !event.metaKey
  if (!isLetter) return
  event.stopPropagation() // letters are shortcuts outside of the menu

  const buttons = getButtons()
  const index = buttons.indexOf(event.target as HTMLButtonElement)
  const fromNext = [...buttons.slice(index + 1), ...buttons.slice(0, index + 1)]
  const letter = event.key.toLowerCase()
  fromNext.find((button) => button.textContent.trim().toLowerCase().startsWith(letter))?.focus()
}

function getButtons() {
  return [...popover.value!.querySelectorAll('button')]
}
</script>

<template>
  <Teleport v-if="menuRequest" :to="container">
    <div
      ref="popover"
      popover="auto"
      role="menu"
      class="floating menu"
      :style="{ ...position, minWidth: menuRequest.position.minWidth && `${menuRequest.position.minWidth}px` }"
      @toggle="onToggle"
      @keydown="onKeydown"
      @keydown.down.prevent="moveFocus($event, 1)"
      @keydown.up.prevent="moveFocus($event, -1)"
    >
      <div v-if="menuRequest.header" class="header">
        <strong class="truncate">{{ menuRequest.header.title }}</strong>
        <span class="truncate quiet">{{ menuRequest.header.text }}</span>
      </div>
      <div v-for="(group, i) in menuRequest.groups" :key="i" class="group" role="group" :aria-label="group.label">
        <div v-if="group.label" class="group-label" aria-hidden="true">{{ group.label }}</div>
        <button
          v-for="(item, j) in group.items"
          :key="j"
          type="button"
          :role="item.isChosen === undefined ? 'menuitem' : 'menuitemradio'"
          :aria-checked="item.isChosen"
          class="item"
          :class="{ dangerous: item.isDangerous }"
          @click="choose(item)"
        >
          <component :is="item.icon" v-if="item.icon" class="icon" />
          <span class="truncate grow">{{ item.label }}</span>
          <Check v-if="item.isChosen" class="icon small" />
        </button>
      </div>
    </div>
  </Teleport>
</template>

<style scoped>
.menu {
  position: fixed;
  inset: auto;
  margin: 0;
  min-width: 200px;
  max-width: min(420px, calc(100vw - 16px));
  max-height: calc(100dvh - 16px);
  padding: 0.25rem;
  border-radius: 0.75rem;
  overflow-y: auto;
  transform-origin: top;
  animation: pop 0.12s ease-out;
}

.header {
  display: grid;
  margin-bottom: 0.25rem;
  padding: 0.5rem 0.625rem;
  border-bottom: 1px solid var(--line);
  font-size: 13px;
}

.group + .group {
  margin-top: 0.25rem;
  padding-top: 0.25rem;
  border-top: 1px solid var(--line);
}

.group-label {
  padding: 0.35rem 0.625rem 0.2rem;
  font-size: 11.5px;
  font-weight: 500;
  color: var(--text-quiet);
}

.item {
  display: flex;
  align-items: center;
  gap: 0.625rem;
  width: 100%;
  padding: 0.4rem 0.625rem;
  border-radius: 0.5rem;
  font-size: 13px;
  color: var(--text-soft);
  outline: none;
}

.item:hover, .item:focus { background: var(--hover); color: var(--text); }
.item .icon { opacity: 0.55; }
.item[aria-checked='true'] { font-weight: 500; color: var(--text); }
.item[aria-checked='true'] .icon { color: var(--accent-text); opacity: 1; }
.item.dangerous { color: var(--danger); }
.item.dangerous .icon { opacity: 1; }

@media (pointer: coarse) {
  .group-label { padding: 0.5rem 0.75rem 0.1rem; font-size: 13px; }
  .item { min-height: 2.75rem; padding: 0.6rem 0.75rem; font-size: 16px; }
}
</style>
