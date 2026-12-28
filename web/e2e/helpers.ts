import { type Browser, type BrowserContext, devices, expect, type Page, test as base } from '@playwright/test'
import { admin } from './server'

/** Each test gets its own space, and fails when the page has an error. */
export const test = base.extend<{ space: string }>({
  space: async ({ page }, use, info) => {
    const errors: string[] = []
    page.on('pageerror', (error) => errors.push(String(error.stack ?? error)))
    await signIn(page)
    const slug = `t-${info.workerIndex}-${Date.now()}`
    await page.request.post('/api/spaces', { data: { name: `Space ${slug}`, slug, team: 'team' } })
    await use(slug)
    expect(errors).toEqual([])
  },
})

/** All tests of a worker share one session, because the server limits the rate of sign-ins. */
let sessionCookies: Awaited<ReturnType<BrowserContext['cookies']>> | undefined

async function signIn(page: Page) {
  if (sessionCookies) {
    await page.context().addCookies(sessionCookies)
    return
  }
  await page.request.post('/api/session', { data: { email: admin.email, password: admin.password } })
  sessionCookies = await page.context().cookies()
}

export async function openSecondBrowser(browser: Browser) {
  const context = await browser.newContext()
  const page = await context.newPage()
  await signIn(page)
  return page
}

export async function openPhone(browser: Browser) {
  const { defaultBrowserType: _, ...iPhone } = devices['iPhone 15']
  const context = await browser.newContext(iPhone)
  const phone = await context.newPage()
  await signIn(phone)
  return phone
}

export function lines(...textLines: string[]) {
  return textLines.join('\n')
}

/** Saves a page through the API. */
export async function saveNote(page: Page, space: string, path: string, text: string, baseVersion = 0) {
  const response = await page.request.put(`/api/spaces/${space}/notes/${path}`, { data: { text, baseVersion } })
  expect(response.status()).toBe(200)
}

export async function readNote(page: Page, space: string, path: string) {
  const response = await page.request.get(`/api/spaces/${space}/notes/${path}`)
  const note = (await response.json()) as { text: string }
  return note.text
}

export function getEditor(page: Page) {
  return page.getByRole('textbox', { name: 'Page text' })
}

export async function openEditor(page: Page, space: string, path: string) {
  await page.goto(`/s/${space}/${path}`)
  await page.getByRole('button', { name: 'Edit', exact: true }).click()
  await expect(getEditor(page)).toBeFocused()
}

/** Keeps the editor open, and waits until the page is saved. */
export async function saveWithShortcut(page: Page) {
  await page.keyboard.press('Control+s')
  await expect(page.locator('.save-bar')).toHaveCount(0)
}

export async function choose(page: Page, label: string | RegExp, choice: string) {
  await page.getByLabel(label).click()
  await page.getByRole('menuitemradio', { name: choice, exact: true }).click()
  await expect(page.getByLabel(label)).toContainText(choice)
}

export async function chooseInMenu(page: Page, item: string) {
  await page.getByRole('menuitem', { name: item, exact: true }).click()
}
