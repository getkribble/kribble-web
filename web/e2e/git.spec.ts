import { execFileSync } from 'node:child_process'
import { mkdirSync, writeFileSync } from 'node:fs'
import { dirname, join } from 'node:path'
import { pathToFileURL } from 'node:url'
import { expect, type Page } from '@playwright/test'
import { chooseInMenu, getEditor, lines, openPhone, saveNote, test } from './helpers'

const PAGE = lines('# Setup', '', 'Install it first.', '', 'Then start it.', '')

/** A bare repository like at a git host, and the clone of a developer. */
function createRepository(name: string, files: Record<string, string>) {
  const hostFolder = join(process.env.GIT_HOST_FOLDER!, name)
  const workFolder = `${hostFolder}-work`

  function git(folder: string, ...args: string[]) {
    const author = ['-c', 'user.name=Dora Developer', '-c', 'user.email=dora@example.com']
    return execFileSync('git', [...author, '-c', 'core.autocrlf=false', ...args], { cwd: folder, encoding: 'utf8', stdio: 'pipe' })
  }

  function push(changedFiles: Record<string, string>) {
    for (const [path, text] of Object.entries(changedFiles)) {
      mkdirSync(dirname(join(workFolder, path)), { recursive: true })
      writeFileSync(join(workFolder, path), text)
    }
    git(workFolder, 'add', '--all')
    git(workFolder, 'commit', '-qm', 'Change the docs')
    git(workFolder, 'push', '-q', 'origin', 'HEAD:main')
  }

  git(dirname(hostFolder), 'init', '-q', '--bare', '--initial-branch=main', `${name}.git`)
  git(`${hostFolder}.git`, 'config', 'uploadpack.allowFilter', 'true')
  git(`${hostFolder}.git`, 'config', 'uploadpack.allowAnySHA1InWant', 'true')
  git(dirname(hostFolder), 'clone', '-q', `${name}.git`, workFolder)
  push(files)

  return {
    address: pathToFileURL(hostFolder).href,
    push,
    read: (path: string, branch = 'main') => git(`${hostFolder}.git`, 'show', `${branch}:${path}`),
    getLastCommit: (branch = 'main') => git(`${hostFolder}.git`, 'log', '-1', '--format=%an: %s', branch).trim(),
    /** Makes the host refuse every push, like for a protected branch. */
    protect: () => writeFileSync(join(`${hostFolder}.git`, 'hooks/pre-receive'), '#!/bin/sh\necho "main is protected"\nexit 1\n', { mode: 0o755 }),
  }
}

/** Connects the folder backend through the API. */
async function connect(page: Page, space: string, address: string, isMainReadOnly = false) {
  const data = { folder: 'backend', address, isMainReadOnly }
  const response = await page.request.post(`/api/spaces/${space}/git`, { data })
  expect(response.status()).toBe(204)
  await expect.poll(async () => {
    const notes = (await (await page.request.get(`/api/spaces/${space}/notes`)).json()) as unknown[]
    return notes.length
  }).toBeGreaterThan(0)
}

async function appendToPage(page: Page, text: string) {
  await page.getByRole('button', { name: 'Edit', exact: true }).click()
  await expect(getEditor(page)).toBeFocused()
  await page.keyboard.press('Control+End')
  await page.keyboard.type(text)
  await page.getByRole('button', { name: 'Save', exact: true }).click()
  await expect(page.locator('.save-bar')).toHaveCount(0)
}

test('connecting a repository, where every save is a commit', async ({ page, space }) => {
  const repository = createRepository(space, { 'docs/README.md': '# Backend\n\nAll about it.\n', 'docs/setup.md': PAGE, 'main.ts': 'code' })
  await page.goto(`/s/${space}/-/settings#git`)
  await expect(page.getByText('No repositories connected')).toBeVisible()
  await page.getByRole('button', { name: 'Connect a repository' }).click()
  await page.getByLabel('Repository URL').fill(repository.address)
  await page.getByLabel('Folder in the repository').fill('docs')
  await page.getByLabel('Folder in this space').fill('backend')
  await page.getByRole('button', { name: 'Connect', exact: true }).click()
  await expect(page.getByText(/^Synced just now/)).toBeVisible()

  await page.goto(`/s/${space}/backend/setup`)
  const facts = page.locator('.facts')
  await expect(facts.getByRole('button', { name: 'main' })).toBeVisible()
  await appendToPage(page, 'And stop it.')
  await expect.poll(() => repository.read('docs/setup.md')).toBe(`${PAGE}\nAnd stop it.`)
  expect(repository.getLastCommit()).toMatch(/: Update Setup$/)
  await expect(facts.getByText('not in git yet')).toHaveCount(0)

  repository.protect()
  await appendToPage(page, ' For good.')
  await expect(facts.getByText('not in git yet')).toHaveAttribute('title', /main is protected/)
  await expect(page.locator('.side .selected .waiting')).toBeVisible()
})

test('connecting a folder from its menu replaces its pages, and disconnecting keeps them', async ({ page, space }) => {
  const repository = createRepository(space, { 'docs/setup.md': PAGE })
  await saveNote(page, space, 'backend/old.md', '# Old')
  await page.goto(`/s/${space}/`)
  const folder = page.locator('.tree a', { hasText: 'backend' })
  await folder.click({ button: 'right' })
  await chooseInMenu(page, 'Connect a repository')
  await expect(page.getByLabel('Folder in this space')).toHaveValue('backend')
  await page.getByLabel('Repository URL').fill(repository.address)
  await page.getByLabel('Folder in the repository').fill('docs')
  await page.getByRole('button', { name: 'Connect', exact: true }).click()
  await expect(page.getByRole('dialog')).toContainText('1 page will be moved to the trash')
  await page.getByRole('button', { name: 'Replace pages' }).click()
  await expect(page.getByText(/^Synced just now/)).toBeVisible()

  await page.goto(`/s/${space}/backend/`)
  await expect(page.locator('.entry')).toHaveText(/Setup/)
  await folder.click({ button: 'right' })
  await chooseInMenu(page, 'Disconnect')
  await page.getByRole('button', { name: 'Disconnect', exact: true }).click()
  await expect(page.locator('.tree .branch')).toHaveCount(0)
  await expect(page.locator('.entry')).toHaveText(/Setup/)
  await folder.click({ button: 'right' })
  await expect(page.getByRole('menuitem', { name: 'Connect a repository' })).toBeVisible()
})

test('commit messages of its own for a repository', async ({ page, space }) => {
  const repository = createRepository(space, { 'setup.md': PAGE })
  await connect(page, space, repository.address)
  await page.goto(`/s/${space}/-/settings#git`)
  await page.getByRole('button', { name: 'Edit', exact: true }).click()

  await page.getByLabel('Commit message').fill('docs')
  await page.getByRole('button', { name: 'Save', exact: true }).click()
  await expect(page.getByText('The commit message must contain {{Change}}')).toBeVisible()
  await expect(page.getByLabel('Commit message')).toHaveValue('docs')

  await page.getByLabel('Commit message').fill('docs: {{change}}')
  await page.getByRole('button', { name: 'Save', exact: true }).click()
  await expect(page.getByText(/^Synced/)).toBeVisible()
  await page.getByRole('button', { name: 'Edit', exact: true }).click()
  await expect(page.getByLabel('Commit message')).toHaveValue('docs: {{change}}')

  await page.goto(`/s/${space}/backend/setup`)
  await appendToPage(page, 'And stop it.')
  await expect.poll(() => repository.getLastCommit()).toMatch(/: docs: update Setup$/)
})

test('editing a page of a protected branch on a new one', async ({ page, space }) => {
  const repository = createRepository(space, { 'README.md': '# Backend\n\n[Overview](../overview.md)\n', 'setup.md': PAGE })
  await page.request.put(`/api/spaces/${space}/notes/overview.md`, { data: { text: '# Overview\n\nOf all.', baseVersion: 0 } })
  await connect(page, space, repository.address, true)
  await page.goto(`/s/${space}/backend/setup`)
  await expect(page.locator('.page')).toContainText('Then start it.')
  await expect(page.getByRole('button', { name: 'Edit', exact: true })).toHaveCount(0)

  await page.getByRole('button', { name: 'Edit on a branch' }).click()
  await page.getByLabel('Branch name').fill('proposal')
  await page.getByRole('button', { name: 'Create and edit' }).click()
  await expect(getEditor(page)).toBeFocused()
  await page.keyboard.press('Control+End')
  await page.keyboard.type('A proposal.')
  await page.getByRole('button', { name: 'Save', exact: true }).click()
  await expect(page.locator('.page')).toContainText('A proposal.')
  await expect.poll(() => repository.read('setup.md', 'proposal')).toContain('A proposal.')
  expect(repository.read('setup.md')).toBe(PAGE)

  await page.keyboard.press('Control+k')
  await page.getByRole('searchbox').fill('install')
  await expect(page.locator('.results').getByText('proposal › backend')).toBeVisible()
  await expect(page.locator('.results li', { hasText: `Space ${space}` })).toHaveCount(1)
  await page.keyboard.press('Escape') // clears the field
  await page.keyboard.press('Escape')

  await page.getByRole('button', { name: 'Leave proposal' }).click()
  await expect(page).toHaveURL(`/s/${space}/backend/setup`)
  await expect(page.locator('.page')).not.toContainText('A proposal.')

  await page.locator('.facts').getByRole('button', { name: 'main' }).click()
  await page.getByRole('menuitem', { name: 'Open another branch' }).click()
  await page.getByLabel(/^Branch of/).click()
  await page.getByRole('menuitemradio', { name: 'proposal' }).click()
  await page.getByRole('button', { name: 'Open', exact: true }).click()
  await expect(page.locator('.page')).toContainText('A proposal.')
  await page.locator('.side').getByRole('link', { name: /Backend/ }).click()
  await page.locator('.page').getByRole('link', { name: 'Overview' }).click()
  await expect(page).toHaveURL(`/s/${space}/overview`)
  await expect(page.locator('.page')).toContainText('Of all.')
})

test('choosing a version when git changed the same line, on a phone', async ({ browser, page, space }) => {
  const repository = createRepository(space, { 'setup.md': PAGE })
  await connect(page, space, repository.address)
  repository.push({ 'setup.md': PAGE.replace('Install it first.', 'Install version 2.') })
  const mine = PAGE.replace('Install it first.', 'Install it with care.')
  await page.request.put(`/api/spaces/${space}/notes/backend/setup.md`, { data: { text: mine, baseVersion: 1 } })

  const phone = await openPhone(browser)
  await phone.goto(`/s/${space}/backend/setup`)
  // The commit is delayed, then git fetches and merges.
  await expect(phone.getByText('conflict with git')).toBeVisible({ timeout: 15_000 })
  await phone.getByText('conflict with git').tap()
  await phone.getByText('Install version 2.').tap()
  const overflow = await phone.evaluate(() => document.documentElement.scrollWidth - innerWidth)
  expect(overflow).toBeLessThanOrEqual(0)
  await phone.getByRole('button', { name: 'Save', exact: true }).tap()

  await expect(phone.locator('.page')).toContainText('Install version 2.')
  await expect(phone.getByText('conflict with git')).toHaveCount(0)
  await phone.context().close()
})
