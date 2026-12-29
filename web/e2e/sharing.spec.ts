import { expect, type Browser, type Page } from '@playwright/test'
import { openPhone, saveNote, test } from './helpers'

/** Returns the address of the new link. */
async function createLink(page: Page, expiry?: string) {
  const dialog = page.getByRole('dialog')
  if (expiry) {
    await dialog.locator('.select').click()
    await page.getByRole('menuitemradio', { name: expiry, exact: true }).click()
  }
  await dialog.getByRole('button', { name: 'Create link' }).click()
  await expect(dialog.getByRole('button', { name: 'Copied' })).toBeVisible()
  return page.evaluate(() => navigator.clipboard.readText())
}

async function openVisitor(browser: Browser, address: string) {
  const context = await browser.newContext()
  const visitor = await context.newPage()
  await visitor.goto(address)
  return visitor
}

test('a shared folder opens without an account, with only its own pages', async ({ page, space, browser }) => {
  await saveNote(page, space, 'Bank/guides/index.md', '# Guides\n\nStart with [the setup](deep/setup.md).')
  await saveNote(page, space, 'Bank/guides/deep/setup.md', '# Setup\n\n![Plan](../_assets/plan.svg)\n\nSee [salaries](../../salaries.md).')
  await saveNote(page, space, 'Bank/salaries.md', '# Salaries')
  const picture = '<svg xmlns="http://www.w3.org/2000/svg" width="40" height="20"/>'
  await page.request.post(`/api/spaces/${space}/files/Bank/guides/_assets/plan.svg`, { data: Buffer.from(picture) })

  await page.goto(`/s/${space}/Bank/guides/`)
  await page.locator('.tree a', { hasText: 'Guides' }).click({ button: 'right' })
  await page.getByRole('menuitem', { name: 'Share with a link' }).click()
  const address = await createLink(page)

  const visitor = await openVisitor(browser, address)
  await expect(visitor.locator('.page h1')).toHaveText('Guides')
  await expect(visitor.getByText('Bank')).toHaveCount(0)
  await expect(visitor.getByRole('button', { name: 'Edit' })).toHaveCount(0)

  await visitor.locator('.page').getByRole('link', { name: 'the setup' }).click()
  await expect(visitor.locator('.page h1')).toHaveText('Setup')
  await expect(visitor.locator('.side .selected')).toHaveText('Setup')
  expect(await visitor.locator('.page img').evaluate((image: HTMLImageElement) => image.decode().then(() => image.naturalWidth))).toBe(40)
  await visitor.reload()
  await expect(visitor.locator('.page h1')).toHaveText('Setup')

  await visitor.locator('.page').getByRole('link', { name: 'salaries' }).click()
  await expect(visitor.getByText('This page isn’t shared.')).toBeVisible()
  await visitor.goBack()
  await expect(visitor.locator('.page h1')).toHaveText('Setup')

  await visitor.goto(`/s/${space}/`)
  await expect(visitor).toHaveURL(/sign-in/)
  await visitor.context().close()
})

test('a link to a page can expire, and stops working once it is removed', async ({ page, space, browser }) => {
  await saveNote(page, space, 'Offer.md', '# Offer\n\n## Price\n\ntext\n\n## Terms\n\ntext')
  await page.goto(`/s/${space}/Offer`)
  await page.locator('.tree a.selected').click({ button: 'right' })
  await page.getByRole('menuitem', { name: 'Share with a link' }).click()
  const dialog = page.getByRole('dialog')
  const address = await createLink(page, 'After 1 day')
  await expect(dialog.locator('.rows li')).toContainText('Expires')
  await createLink(page, 'Never')
  await expect(dialog.locator('.rows li')).toHaveCount(2)
  await expect(dialog.locator('.rows li').last()).toContainText('Never expires')

  const visitor = await openVisitor(browser, address)
  await expect(visitor.locator('.page h1')).toHaveText('Offer')
  await expect(visitor.locator('.side')).toHaveCount(0)
  await visitor.getByRole('navigation', { name: 'On this page' }).getByText('Terms').click()
  await expect(visitor).toHaveURL(/#terms$/)

  await dialog.getByRole('button', { name: 'Remove' }).first().click()
  await expect(dialog.locator('.rows li')).toHaveCount(1)
  await visitor.reload()
  await expect(visitor.getByText('This link has expired or was removed.')).toBeVisible()
  await visitor.context().close()
})

test('a whole space can be shared, and read on a phone', async ({ page, space, browser }) => {
  await saveNote(page, space, 'guides/setup.md', '# Setup\n\ntext')
  await saveNote(page, space, 'Plan v1.2.md', '# Plan v1.2')
  await page.goto(`/s/${space}/`)
  await page.locator('.side .space', { hasText: space }).click({ button: 'right' })
  await page.getByRole('menuitem', { name: 'Share with a link' }).click()
  const address = await createLink(page)

  const phone = await openPhone(browser)
  await phone.context().clearCookies()
  await phone.goto(address)
  await expect(phone.locator('.page h1')).toHaveText(`Space ${space}`)
  await phone.getByTitle('Show or hide the sidebar').click()
  await phone.locator('.tree').getByText('guides').click()
  await phone.locator('.side').getByText('Setup').click()
  await expect(phone.locator('.page h1')).toHaveText('Setup')
  await expect(phone.locator('.side')).toHaveCount(0)
  expect(await phone.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)

  await phone.goto(`${address}/Plan%20v1.2`)
  await expect(phone.locator('.page h1')).toHaveText('Plan v1.2')
  await phone.context().close()
})
