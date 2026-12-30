import { type Component, shallowRef } from 'vue'

export interface MenuItem {
  label: string
  /** Choices have a check mark instead. */
  icon?: Component
  action: () => unknown
  isDangerous?: boolean
  /** For one of several choices: whether it is the current one. */
  isChosen?: boolean
}

export interface MenuGroup {
  /** Shown above the items. */
  label?: string
  items: MenuItem[]
}

interface MenuHeader {
  title: string
  text: string
}

interface MenuPosition {
  /** The top corner of the menu in the window. */
  x: number
  y: number
  corner: 'left' | 'right'
  minWidth?: number
}

interface MenuRequest {
  groups: MenuGroup[]
  header?: MenuHeader
  position: MenuPosition
  /** The clicked element. */
  opener: HTMLElement
}

const DISTANCE_TO_BUTTON = 4

export const menuRequest = shallowRef<MenuRequest | null>(null)

/** Groups without items are left out. */
export function openMenu(event: MouseEvent, groups: MenuGroup[], header?: MenuHeader) {
  const isAtPointer = event.type === 'contextmenu'
  const button = (event.currentTarget as HTMLElement).getBoundingClientRect()
  requestMenu(event, {
    groups: groups.filter((group) => group.items.length > 0),
    header,
    position: isAtPointer
      ? { x: event.clientX, y: event.clientY, corner: 'left' }
      : { x: button.right, y: button.bottom + DISTANCE_TO_BUTTON, corner: 'right' },
  })
}

/** Opens a list of choices, as wide as its button. */
export function openChoices(event: MouseEvent, choices: MenuItem[]) {
  openWideMenu(event, [{ items: choices }])
}

/** Opens a menu that is at least as wide as its button. Groups without items are left out. */
export function openWideMenu(event: MouseEvent, groups: MenuGroup[]) {
  const button = (event.currentTarget as HTMLElement).getBoundingClientRect()
  requestMenu(event, {
    groups: groups.filter((group) => group.items.length > 0),
    position: { x: button.left, y: button.bottom + DISTANCE_TO_BUTTON, corner: 'left', minWidth: button.width },
  })
}

function requestMenu(event: MouseEvent, request: Omit<MenuRequest, 'opener'>) {
  event.preventDefault()
  event.stopPropagation()
  const opener = event.currentTarget as HTMLElement
  const isSecondClick = event.type === 'click' && opener === closedOpener
  closedOpener = null
  if (!isSecondClick) menuRequest.value = { ...request, opener }
}

// ---- a second click on the same button ----

/** The button whose menu was open at the last pointerdown. */
let closedOpener: HTMLElement | null = null

// A press outside of the menu closes it. Without this, the click that follows on the same button
// would open it again.
addEventListener('pointerdown', (event) => {
  const opener = menuRequest.value?.opener ?? null
  const clickArea = opener?.closest('label') ?? opener // a click on a label also clicks its button
  closedOpener = clickArea?.contains(event.target as Node) ? opener : null
}, { capture: true })
