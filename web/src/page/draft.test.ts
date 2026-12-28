import { beforeEach, expect, test } from 'vitest'
import type { MergeSegment, MergeTexts } from '../engine'
import { ApiError } from '../errors'
import { Draft, type DraftDependencies, type TextVersion } from './draft'

class FakeServer implements DraftDependencies {
  page: TextVersion = { text: 'a\nb\nc', version: 1 }
  error: Error | null = null
  saveCount = 0

  async load() {
    return { ...this.page }
  }

  async save(text: string, baseVersion: number) {
    await Promise.resolve()
    if (this.error) throw this.error
    if (baseVersion !== this.page.version) throw new ApiError(409, 'changed')
    this.saveCount++
    this.page = { text, version: this.page.version + 1 }
    return { version: this.page.version }
  }

  /** Merges line by line, which is enough because no test adds or removes a line. */
  merge({ base, mine, theirs }: MergeTexts): MergeSegment[] {
    const baseLines = splitLines(base)
    const myLines = splitLines(mine)
    const theirLines = splitLines(theirs)

    return baseLines.map((baseLine, i) => {
      const myLine = myLines[i]!
      const theirLine = theirLines[i]!
      const isConflict = myLine !== baseLine && theirLine !== baseLine && myLine !== theirLine
      if (isConflict) return { isConflict, text: '', mine: myLine, theirs: theirLine }
      return { isConflict, text: myLine === baseLine ? theirLine : myLine, mine: '', theirs: '' }
    })
  }

  /** Returns the new version. */
  saveByOther(text: string) {
    this.page = { text, version: this.page.version + 1 }
    return this.page.version
  }
}

function splitLines(text: string) {
  return text.split(/(?<=\n)/)
}

let server: FakeServer

function openDraft() {
  return new Draft(server.page.text, { ...server.page }, server)
}

beforeEach(() => {
  server = new FakeServer()
})

test('nothing goes to the server before the user saves', async () => {
  const draft = openDraft()
  draft.edit('x')
  expect(draft.state).toBe('changed')
  expect(server.saveCount).toBe(0)

  expect(await draft.save()).toBe(true)
  expect(draft.state).toBe('saved')
  expect(server.saveCount).toBe(1)
  expect(server.page).toEqual({ text: 'x', version: 2 })
})

test('typing the saved text again is no change', () => {
  const draft = openDraft()
  draft.edit('x')
  draft.edit('a\nb\nc')
  expect(draft.state).toBe('saved')
})

test('discarding goes back to the text on the server', async () => {
  const draft = openDraft()
  draft.edit('A\nb\nc')
  await draft.handleServerVersion(server.saveByOther('a\nb\nC'))
  expect(draft.text).toBe('A\nb\nC')

  await draft.discard()
  expect(draft.text).toBe('a\nb\nC')
  expect(draft.state).toBe('saved')
  expect(server.saveCount).toBe(0)
})

test('discarding during a conflict shows what the other one saved', async () => {
  const draft = openDraft()
  draft.edit('mine\nb\nc')
  server.saveByOther('theirs\nb\nc')
  await draft.save()
  expect(draft.state).toBe('conflict')

  await draft.discard()
  expect(draft.text).toBe('theirs\nb\nc')
  expect(draft.state).toBe('saved')
})

test('what is typed during a save is saved after it', async () => {
  const draft = openDraft()
  draft.edit('one')
  const save = draft.save()
  draft.edit('two')
  await save
  expect(server.page.text).toBe('two')
  expect(draft.state).toBe('saved')
})

test('saving merges changes of two people', async () => {
  const draft = openDraft()
  draft.edit('A\nb\nc')
  server.saveByOther('a\nb\nC')
  await draft.save()
  expect(draft.text).toBe('A\nb\nC')
  expect(server.page).toEqual({ text: 'A\nb\nC', version: 3 })
})

test('a change of someone else shows up when the user changed nothing', async () => {
  const draft = openDraft()
  await draft.handleServerVersion(server.saveByOther('a\nB\nc'))
  expect(draft.text).toBe('a\nB\nc')
  expect(draft.state).toBe('saved')
  expect(server.saveCount).toBe(0)
})

test('our own save is not taken for someone else’s', async () => {
  const draft = openDraft()
  draft.edit('mine')
  await Promise.all([draft.save(), draft.handleServerVersion(2)])
  expect(draft.text).toBe('mine')
})

test('when two people changed the same line, the user chooses and nothing is lost', async () => {
  const draft = openDraft()
  draft.edit('mine\nb\nc')
  await draft.handleServerVersion(server.saveByOther('theirs\nb\nc'))
  // The user isn't interrupted while typing.
  expect(draft.state).toBe('changed')
  expect(draft.text).toBe('mine\nb\nc')

  expect(await draft.save()).toBe(false)
  expect(draft.state).toBe('conflict')
  expect(draft.text).toBe('mine\nb\nc')
  expect(server.page.text).toBe('theirs\nb\nc')
  const conflicts = draft.mergeSegments.filter((segment) => segment.isConflict)
  expect(conflicts).toEqual([{ isConflict: true, text: '', mine: 'mine\n', theirs: 'theirs\n' }])

  draft.postponeConflict()
  expect(draft.state).toBe('changed')

  await draft.save()
  expect(await draft.resolveConflict('both\nb\nc')).toBe(true)
  expect(draft.state).toBe('saved')
  expect(server.page.text).toBe('both\nb\nc')
})

test('what others save while the user chooses isn’t overwritten', async () => {
  const draft = openDraft()
  draft.edit('mine\nb\nc')
  server.saveByOther('theirs\nb\nc')
  await draft.save()
  server.saveByOther('theirs\nb\nC')
  await draft.resolveConflict('both\nb\nc')
  expect(server.page.text).toBe('both\nb\nC')
})

test('a save that failed can be tried again', async () => {
  const draft = openDraft()
  server.error = new TypeError('Failed to fetch')
  draft.edit('x')
  expect(await draft.save()).toBe(false)
  expect(draft.state).toBe('failed')
  expect(draft.errorMessage).toBe('Failed to fetch')
  expect(draft.text).toBe('x')

  server.error = null
  expect(await draft.save()).toBe(true)
  expect(server.page.text).toBe('x')
})

test('a draft from an earlier visit merges with what others saved since', async () => {
  const base = { ...server.page }
  server.saveByOther('a\nb\nC')
  const draft = new Draft('A\nb\nc', base, server)
  expect(draft.state).toBe('changed')
  await draft.save()
  expect(server.page.text).toBe('A\nb\nC')
})
