import { existsSync } from 'node:fs'
import { join } from 'node:path'
import { afterEach, expect, test, vi } from 'vitest'
import { runCommand } from '../src/cli'
import { createTempFolder } from './temp-folder'

const output = vi.spyOn(console, 'log').mockImplementation(() => undefined)
vi.spyOn(console, 'error').mockImplementation(() => undefined)
afterEach(() => output.mockClear())

function getOutput() {
  return output.mock.calls.flat().join('\n')
}

test('check lists mistakes, and says with its exit code whether there are any', async () => {
  const root = await createTempFolder({ 'a.md': '# A\n\n[gone](b.md)', 'good/c.md': '# C' })
  expect(await runCommand(['check', root])).toBe(1)
  expect(getOutput()).toMatch(/^a\.md:3: /)
  expect(await runCommand(['check', join(root, 'good')])).toBe(0)
})

test('render and draw print pages and drawings', async () => {
  const root = await createTempFolder({ 'a.md': '# A', 'b.chart': 'bar\nA: 1', 'c.txt': 'A -> B' })
  await runCommand(['render', join(root, 'a.md')])
  expect(getOutput()).toContain('<h1 id="a">')
  output.mockClear()
  await runCommand(['draw', join(root, 'b.chart'), '--dark'])
  await runCommand(['draw', '--kind', 'sequence', join(root, 'c.txt')])
  expect(getOutput().match(/<svg/g)).toHaveLength(2)
})

test('export takes fields', async () => {
  const root = await createTempFolder({ 'a.md': '# A' })
  const target = join(root, 'a.docx')
  await runCommand(['export', join(root, 'a.md'), target, '--field', 'Owner=Anna=B', '--field', 'Version=2'])
  expect(existsSync(target)).toBe(true)
  await expect(runCommand(['export', 'a.md', target, '--field', 'Owner'])).rejects.toThrow('Name=value')
})

test('says what is missing', async () => {
  await expect(runCommand(['nothing'])).rejects.toThrow('there is no command "nothing"')
  await expect(runCommand(['pull'])).rejects.toThrow('usage: pull <space>')
  await expect(runCommand(['login', 'https://notes.example.com'])).rejects.toThrow('login <profile> <server>')
  await expect(runCommand(['site', 'prepare', 'x'])).rejects.toThrow('usage: site prepare')
})
