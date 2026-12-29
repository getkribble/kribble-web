import type { Space } from '../api'
import { getFolder } from '../paths'

/** A space, or one of its folders. The folder is empty for the whole space. */
export interface Place {
  space: string
  spaceName: string
  folder: string
}

/** Splits "words in:place". Null without "in:". */
export function splitQuery(query: string) {
  const match = /^(.*\s)?in:(.*)$/i.exec(query)
  if (!match) return null
  return { words: (match[1] ?? '').trim(), place: match[2]!.trimStart() }
}

/** The space of "Space/folder". Undefined before the slash is entered. */
export function findTypedSpace(typedPlace: string, spaces: Space[]) {
  return spaces.find((space) => typedPlace.toLowerCase().startsWith(`${space.name.toLowerCase()}/`))
}

export function findSpaces(typedPlace: string, spaces: Space[]): Place[] {
  const matches = spaces.filter((space) => space.name.toLowerCase().includes(typedPlace.toLowerCase()))
  return matches.map((space) => ({ space: space.slug, spaceName: space.name, folder: '' }))
}

export function findFolders(typedPlace: string, space: Space, folders: string[]): Place[] {
  const typedFolder = typedPlace.slice(space.name.length + 1).toLowerCase()
  const matches = folders.filter((folder) => folder.toLowerCase().includes(typedFolder))
  return matches.map((folder) => ({ space: space.slug, spaceName: space.name, folder }))
}

/** All folders with these pages, including the folders around them. */
export function getFolders(pages: { path: string }[]) {
  const folders = new Set<string>()
  for (const page of pages) {
    for (let folder = getFolder(page.path); folder; folder = getFolder(folder)) folders.add(folder)
  }
  return [...folders].sort((a, b) => a.localeCompare(b))
}

export function getPlaceName({ spaceName, folder }: Place) {
  return [spaceName, ...folder.split('/').filter(Boolean)].join(' › ')
}
