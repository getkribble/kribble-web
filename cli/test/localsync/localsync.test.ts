import { readdir, symlink } from 'node:fs/promises'
import { join } from 'node:path'
import { describe, expect, onTestFinished, test, vi } from 'vitest'
import { readFileIfExists, writeFileInFolders } from '../../src/files'
import { list } from '../../src/localsync/list'
import { pull } from '../../src/localsync/pull'
import { push } from '../../src/localsync/push'
import { createTempFolder } from '../temp-folder'
import { PretendServer, TOKEN } from '../pretend-server'

const ORIGINAL = '# A\n\nfirst\n\nmiddle\n\nlast\n'
const CHANGED_FIRST = '# A\n\nFIRST\n\nmiddle\n\nlast\n'
const CHANGED_LAST = '# A\n\nfirst\n\nmiddle\n\nLAST\n'
const CHANGED_BOTH = '# A\n\nFIRST\n\nmiddle\n\nLAST\n'
const OTHERWISE_LAST = '# A\n\nfirst\n\nmiddle\n\nthe end\n'

async function pullNewFolder(pages: Record<string, string>, onlyPaths?: string[]) {
  const server = new PretendServer()
  for (const [path, text] of Object.entries(pages)) server.save(path, text)
  const address = await server.start()
  onTestFinished(() => server.stop())
  vi.stubEnv('KRIBBLE_SERVER', address)
  vi.stubEnv('KRIBBLE_TOKEN', TOKEN)
  const root = await createTempFolder()
  const folder = {
    server,
    root,
    /** Returns what it reports. */
    async pull(onlyPaths?: string[]) {
      const lines: string[] = []
      await pull('team', root, (line) => lines.push(line), { onlyPaths })
      return lines
    },
    push: () => push(root, () => {}),
    read: (path: string) => readFileIfExists(join(root, path)),
    write: (path: string, text: string) => writeFileInFolders(join(root, path), text),
  }
  await folder.pull(onlyPaths)
  return folder
}

test('pull writes pages and files', async () => {
  const folder = await pullNewFolder({ 'Guides/Első lépés.md': ORIGINAL })
  expect(await folder.read('Guides/Első lépés.md')).toBe(ORIGINAL)
  expect(await folder.read('_assets/map.png')).toBe('a map')
})

const TWO_FOLDERS = {
  'start.md': ORIGINAL,
  'guides/quests.md': '# Quests\n\n![](../_assets/map.png)\n',
  'guides/api/events.md': ORIGINAL,
  'guides-old/quests.md': ORIGINAL,
}

test('pull gets only the chosen folders and pages, with the pictures that they use', async () => {
  const folder = await pullNewFolder(TWO_FOLDERS, ['guides\\', 'start.md'])
  expect(folder.server.downloads.sort()).toEqual(['_assets/map.png', 'guides/api/events.md', 'guides/quests.md', 'start.md'])
  expect(await folder.read('guides/api/events.md')).toBe(ORIGINAL)

  folder.server.downloads.length = 0
  await folder.pull(['guides/api'])
  expect(folder.server.downloads).toEqual([])
})

test('pull of a folder leaves the others as they are', async () => {
  const folder = await pullNewFolder(TWO_FOLDERS)
  folder.server.save('start.md', CHANGED_FIRST)
  folder.server.pages.delete('guides-old/quests.md')
  folder.server.pages.delete('guides/api/events.md')
  await folder.pull(['guides'])
  expect(await folder.read('start.md')).toBe(ORIGINAL)
  expect(await folder.read('guides-old/quests.md')).toBe(ORIGINAL)
  expect(await folder.read('guides/api/events.md')).toBeUndefined()

  await folder.pull()
  expect(await folder.read('start.md')).toBe(CHANGED_FIRST)
  expect(await folder.read('guides-old/quests.md')).toBeUndefined()
})

test('push from a pulled folder sends only what changed', async () => {
  const folder = await pullNewFolder(TWO_FOLDERS, ['guides'])
  await folder.write('guides/api/events.md', CHANGED_FIRST)
  await folder.push()
  expect(folder.server.pages.size).toBe(4)
  expect(folder.server.pages.get('guides/api/events.md')!.text).toBe(CHANGED_FIRST)
})

test('pull reports a folder that the space does not have', async () => {
  const folder = await pullNewFolder(TWO_FOLDERS)
  await expect(folder.pull(['guide'])).rejects.toThrow('no page or folder guide')
})

test('pull gets many pages', async () => {
  const pages = Object.fromEntries(Array.from({ length: 35 }, (_, i) => [`${i}.md`, `# Page ${i}\n`]))
  const folder = await pullNewFolder(pages)
  for (const [path, text] of Object.entries(pages)) expect(await folder.read(path)).toBe(text)
})

test('list shows what is directly in a folder', async () => {
  await pullNewFolder(TWO_FOLDERS)
  const listFolder = async (path: string) => {
    const lines: string[] = []
    await list('team', path, (line) => lines.push(line))
    return lines
  }
  expect(await listFolder('')).toEqual(['guides/  (2 pages)', 'guides-old/  (1 page)', 'start.md  Title of start.md'])
  expect(await listFolder('guides/')).toEqual(['guides/api/  (1 page)', 'guides/quests.md  Title of guides/quests.md'])
  await expect(listFolder('guide')).rejects.toThrow('no folder guide')
})

test('pull refuses a folder that has another space', async () => {
  const folder = await pullNewFolder({ 'a.md': ORIGINAL })
  await expect(pull('other', folder.root, () => {})).rejects.toThrow('contains the space team')
})

test.each(['pull', 'push'] as const)('%s sends no token to a server that only the folder names', async (command) => {
  const folder = await pullNewFolder({ 'a.md': ORIGINAL })
  vi.stubEnv('KRIBBLE_SERVER', 'https://notes.example.com')
  await expect(folder[command]()).rejects.toThrow('the login is for https://notes.example.com')
})

test('push sends only what changed', async () => {
  const folder = await pullNewFolder({ 'a.md': ORIGINAL, 'b.md': ORIGINAL })
  await folder.write('a.md', CHANGED_FIRST)
  await folder.write('new.md', '# New\n')
  await folder.write('_assets/new.png', 'a picture')
  await folder.push()
  expect(folder.server.pages.get('a.md')!.text).toBe(CHANGED_FIRST)
  expect(folder.server.pages.get('new.md')!.text).toBe('# New\n')
  expect(folder.server.pages.get('b.md')!.version).toBe(1)
  expect(folder.server.files.get('_assets/new.png')).toBe('a picture')
})

test('push creates an empty page', async () => {
  const folder = await pullNewFolder({})
  await folder.write('empty.md', '')
  await folder.push()
  expect(folder.server.pages.get('empty.md')).toEqual({ path: 'empty.md', version: 1, text: '' })
})

describe.each(['pull', 'push'] as const)('%s', (command) => {
  test('merges changes on both sides', async () => {
    const folder = await pullNewFolder({ 'a.md': ORIGINAL })
    await folder.write('a.md', CHANGED_FIRST)
    folder.server.save('a.md', CHANGED_LAST)
    await folder[command]()
    expect(await folder.read('a.md')).toBe(CHANGED_BOTH)
  })

  test('overwrites nothing in a conflict', async () => {
    const folder = await pullNewFolder({ 'a.md': ORIGINAL })
    await folder.write('a.md', CHANGED_LAST)
    folder.server.save('a.md', OTHERWISE_LAST)
    await expect(folder[command]()).rejects.toThrow('nothing was overwritten')
    expect(await folder.read('a.md')).toBe(CHANGED_LAST)
    expect(folder.server.pages.get('a.md')!.text).toBe(OTHERWISE_LAST)
  })

  test('overwrites no picture that changed on both sides', async () => {
    const folder = await pullNewFolder({})
    await folder.write('_assets/map.png', 'my map')
    folder.server.files.set('_assets/map.png', 'their map')
    await expect(folder[command]()).rejects.toThrow('nothing was overwritten')
    expect(await folder.read('_assets/map.png')).toBe('my map')
    expect(folder.server.files.get('_assets/map.png')).toBe('their map')
  })
})

test('pull gets a picture that changed only on the server', async () => {
  const folder = await pullNewFolder({})
  folder.server.files.set('_assets/map.png', 'a new map')
  await folder.pull()
  expect(await folder.read('_assets/map.png')).toBe('a new map')
})

test('pull deletes only pages that did not change here', async () => {
  const folder = await pullNewFolder({ 'unchanged.md': ORIGINAL, 'changed.md': ORIGINAL })
  await folder.write('changed.md', CHANGED_FIRST)
  folder.server.pages.clear()
  await folder.pull()
  expect(await folder.read('unchanged.md')).toBeUndefined()
  expect(await folder.read('changed.md')).toBe(CHANGED_FIRST)
})

const FORBIDDEN_PATHS = [
  '../elsewhere.md', 'a/../../elsewhere.md', '/elsewhere.md', '.git/hooks/post-checkout', '.vscode/tasks.json', 'a/.Git/config',
  'node_modules/a/index.js', 'Node_Modules/a/index.js', 'a\\..\\..\\b.md', '_assets/.envrc',
]

test.each(FORBIDDEN_PATHS)('the server cannot write to %s', async (path) => {
  const folder = await pullNewFolder({})
  folder.server.save(path, ORIGINAL)
  folder.server.save('z.md', ORIGINAL)
  const before = await readdir(folder.root)
  expect((await folder.pull())[0]).toContain("isn't allowed")
  expect(await folder.read('z.md')).toBe(ORIGINAL)
  expect((await readdir(folder.root)).sort()).toEqual([...before, 'z.md'].sort())
})

test.runIf(process.platform === 'win32')('the server cannot write to a hidden folder by its short name', async () => {
  const folder = await pullNewFolder({})
  folder.server.save('git~1/config.md', ORIGINAL)
  folder.server.save('notes ~5 minutes.md', ORIGINAL)
  expect((await folder.pull())[0]).toContain("isn't allowed")
  expect(await folder.read('notes ~5 minutes.md')).toBe(ORIGINAL)
})

test('the server cannot write into linked folders', async () => {
  const folder = await pullNewFolder({})
  const elsewhere = await createTempFolder({})
  await symlink(elsewhere, join(folder.root, 'linked'), 'junction')
  folder.server.save('linked/a.md', ORIGINAL)
  expect((await folder.pull())[0]).toContain('symbolic link')
  expect(await readdir(elsewhere)).toEqual([])
})
