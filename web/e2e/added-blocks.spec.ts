import { expect } from '@playwright/test'
import { getEditor, lines, openEditor, saveNote, saveWithShortcut, readNote, test } from './helpers'

const PAGE = lines('# News', '', ':::timeline', '### March', 'The **first** customers.', '', '### June', 'More of them.', ':::', '', 'end')

test('a block that an administrator added works for reading and for editing', async ({ page, space }) => {
  await saveNote(page, space, 'a.md', PAGE)
  await page.goto(`/s/${space}/a`)
  const march = page.getByText('The first customers.')
  await expect(page.locator('.page ul.timeline > li')).toHaveCount(2)
  await expect(page.locator('.page ul.timeline')).toHaveCSS('border-left-width', '2px')
  await page.getByRole('button', { name: 'March' }).click()
  await expect(march).toBeHidden()

  // The editor shows it as readers see it, until the cursor is in it.
  await openEditor(page, space, 'a.md')
  await expect(getEditor(page).locator('ul.timeline > li')).toHaveCount(2)
  await getEditor(page).getByRole('button', { name: 'March' }).click()
  await expect(getEditor(page).locator('.timeline-content').first()).toBeHidden()
  await getEditor(page).getByText('More of them.').click()
  await expect(getEditor(page).getByText('timeline', { exact: true })).toBeVisible()
  await page.keyboard.press('End')
  await page.keyboard.type(' And more.')
  await saveWithShortcut(page)
  expect(await readNote(page, space, 'a.md')).toBe(PAGE.replace('More of them.', 'More of them. And more.'))
})

test('a site has the block too', async ({ page, space }) => {
  await saveNote(page, space, 'index.md', PAGE)
  const site = { folder: '', slug: space, target: '', isPublic: true, settings: { title: 'Docs' }, generator: 'VitePress' }
  expect((await page.request.post(`/api/spaces/${space}/sites`, { data: site })).ok()).toBe(true)
  await expect.poll(async () => (await page.request.get(`/sites/${space}/`)).status(), { timeout: 30_000 }).toBe(200)

  await page.goto(`/sites/${space}/`)
  await expect(page.locator('ul.timeline')).toHaveCSS('border-left-width', '2px')
  await expect(async () => {
    await page.getByRole('button', { name: 'March' }).click()
    await expect(page.getByText('The first customers.')).toBeHidden({ timeout: 500 })
  }).toPass()
})
