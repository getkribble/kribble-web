import { expect, type Locator, type Page } from '@playwright/test'
import { admin } from './server'
import { choose, chooseInMenu, getEditor, lines, openEditor, openPhone, openSecondBrowser, readNote, saveNote, saveWithShortcut, test } from './helpers'

/** Pastes like a browser, with the clipboard formats of another program. */
async function paste(page: Page, { html = '', plain = 'x' }) {
  await getEditor(page).evaluate((target, clipboard) => {
    const clipboardData = new DataTransfer()
    if (clipboard.html) clipboardData.setData('text/html', clipboard.html)
    clipboardData.setData('text/plain', clipboard.plain)
    target.dispatchEvent(new ClipboardEvent('paste', { clipboardData, bubbles: true, cancelable: true }))
  }, { html, plain })
}

test('signing in, and making the first page', async ({ page, space }) => {
  await page.context().clearCookies()
  await page.goto(`/s/${space}/`)
  await page.getByLabel('Email address').fill(admin.email)
  await page.getByLabel('Password').fill(admin.password)
  await page.getByRole('button', { name: 'Sign in' }).click()
  await page.getByRole('button', { name: 'New page' }).first().click()
  await expect(getEditor(page)).toBeFocused()
  await expect(page.locator('.tree a.selected')).toContainText('Untitled')
  await page.keyboard.press('Backspace')
  await page.keyboard.type('Árvíz: 1/2')
  await expect(page.locator('.tree a.selected')).toContainText('Árvíz: 1/2')
  await page.keyboard.press('Enter')
  await page.keyboard.type('Hello **there**')
  expect(await (await page.request.get(`/api/spaces/${space}/notes`)).json()).toEqual([])
  await expect(page.locator('.save-bar')).toContainText('Not saved')
  await page.getByRole('button', { name: 'Save' }).click()
  await expect(page.locator('.page strong')).toHaveText('there')
  await expect(page).toHaveURL(new RegExp(`${encodeURIComponent('Árvíz 1 2')}$`))
  expect(await readNote(page, space, 'Árvíz 1 2.md')).toBe('# Árvíz: 1/2\nHello **there**')
  await expect(page.locator('.tree a.selected')).toHaveText('Árvíz: 1/2')
})

test('new pages stay in the browser until they are saved, and get their title as file name', async ({ page, space }) => {
  await saveNote(page, space, 'guides/Plan.md', '# Plan\n\nWhat we do first.')
  await page.goto(`/s/${space}/guides`)
  await expect(page.locator('.entry .about')).toHaveText('What we do first.')
  const rows = page.locator('.tree .tree a')
  const newPage = page.getByRole('button', { name: 'New page', exact: true }).last()

  await newPage.click()
  await expect(getEditor(page)).toBeFocused()
  await expect(rows).toHaveCount(2)
  await page.goBack()
  await expect(rows).toHaveCount(1)

  await newPage.click()
  await page.keyboard.type('Plan')
  await page.locator('.crumbs a').last().click()
  await page.reload()
  await rows.filter({ hasText: 'New' }).click()
  await expect(getEditor(page)).toContainText('# Plan')
  await page.keyboard.press('Control+End')
  await page.keyboard.type(' B')
  await saveWithShortcut(page)
  await expect(page).toHaveURL(/Plan%20B$/)
  await page.keyboard.type('!') // still editing, at the same place
  await saveWithShortcut(page)
  expect(await readNote(page, space, 'guides/Plan B.md')).toBe('# Plan B!')

  // The file is Untitled until the page has a title.
  await page.getByRole('button', { name: 'Done' }).click()
  await page.keyboard.press('n')
  await expect(getEditor(page)).toBeFocused()
  await page.keyboard.press('Enter')
  await page.keyboard.type('words')
  await saveWithShortcut(page)
  await expect(page).toHaveURL(/Untitled$/)
  await page.keyboard.press('Control+Home')
  await page.keyboard.press('End')
  await page.keyboard.type('Plan')
  await saveWithShortcut(page)
  await expect(page).toHaveURL(/Plan%202$/)
  expect(await readNote(page, space, 'guides/Plan 2.md')).toBe('# Plan\nwords')
  await page.keyboard.type(' C')
  await saveWithShortcut(page)
  expect(await readNote(page, space, 'guides/Plan 2.md')).toBe('# Plan C\nwords')
  await expect(rows).toHaveCount(3)

  for (const file of ['Untitled', 'Untitled%202']) {
    await page.getByRole('button', { name: 'Done' }).click()
    await page.keyboard.press('n')
    await expect(page).toHaveURL(/new%3A/)
    await page.keyboard.press('Enter')
    await page.keyboard.type('words')
    await saveWithShortcut(page)
    await page.keyboard.type(' more')
    await saveWithShortcut(page)
    await expect(page).toHaveURL(new RegExp(`${file}$`))
  }
  await expect(rows).toHaveCount(5)

  await page.getByRole('button', { name: 'Done' }).click()
  await page.keyboard.press('n')
  await page.keyboard.type('Oops')
  await page.waitForTimeout(300) // right after a key, Escape closes the suggestions
  await page.keyboard.press('Escape')
  await page.getByRole('button', { name: 'Discard' }).click()
  await expect(rows).toHaveCount(5)
  await expect(page).toHaveURL(/guides\/$/)
})

test('nothing is saved until the user saves it, and cancelling throws it away', async ({ page, space }) => {
  await saveNote(page, space, 'a.md', 'old')
  await openEditor(page, space, 'a.md')
  await page.keyboard.press('Escape') // no changes, so no confirmation
  await expect(getEditor(page)).toHaveCount(0)
  await page.keyboard.press('e')
  await expect(page.getByRole('button', { name: 'Done' })).toBeVisible()
  await expect(page.locator('.save-bar')).toHaveCount(0)
  await page.keyboard.press('Control+End')
  await page.keyboard.type(' and new')
  const saveBar = page.locator('.save-bar')
  await expect(saveBar).toBeInViewport({ ratio: 1 })

  for (let i = 0; i < 40; i++) await page.keyboard.press('Enter')
  await page.keyboard.type('last')
  const lineBox = (await page.getByText('last').boundingBox())!
  expect(lineBox.y + lineBox.height).toBeLessThan((await saveBar.boundingBox())!.y)
  await page.keyboard.press('Control+Home')
  const firstLineBox = (await page.locator('.cm-line').first().boundingBox())!
  const topBarBox = (await page.locator('header.bar').boundingBox())!
  expect(firstLineBox.y).toBeGreaterThan(topBarBox.y + topBarBox.height)
  await expect(page.getByRole('button', { name: 'Done' })).toHaveCount(0)
  await page.waitForTimeout(1500) // longer than the delay of an autosave
  expect(await readNote(page, space, 'a.md')).toBe('old')
  await page.getByRole('button', { name: 'Cancel' }).click()
  await page.getByRole('button', { name: 'Discard' }).click()
  await expect(page.locator('.page')).toHaveText('old')
  await page.reload()
  await expect(page.locator('.page')).toHaveText('old')
  expect(await readNote(page, space, 'a.md')).toBe('old')
})

test('markup shows only where the cursor is', async ({ page, space }) => {
  await saveNote(page, space, 'a.md', lines(
    ...['# Title', '', 'Some **bold** text', ''],
    ...[':::tabs', '### One', 'x', ':::', ''],
    ...['```diagram', 'Browser -> Server', '```', ''],
    'end',
  ))
  await openEditor(page, space, 'a.md')
  const editorLines = getEditor(page).locator('.cm-line')
  await expect(editorLines.nth(0)).toHaveText('# Title')
  await expect(editorLines.nth(2)).toHaveText('Some bold text')
  await editorLines.nth(2).click()
  await expect(editorLines.nth(0)).toHaveText('Title')
  await expect(editorLines.nth(2)).toHaveText('Some **bold** text')
  await expect(page.locator('.cm-rendered').getByRole('tab')).toHaveText('One')

  await page.locator('.cm-rendered svg:visible').click()
  await expect(page.locator('.cm-drawing-line').nth(1)).toHaveText('Browser -> Server')
  await page.keyboard.press('End')
  await page.keyboard.type('\nServer -> Database')
  await expect(page.locator('.cm-rendered svg:visible')).toContainText('Database')
  await saveWithShortcut(page)

  await editorLines.nth(0).click()
  await page.keyboard.press('Control+End')
  await expect(page.locator('.cm-drawing-line')).toHaveCount(0)
  await page.keyboard.press('ArrowUp')
  await page.keyboard.press('ArrowUp')
  await expect(page.locator('.cm-drawing-line')).toHaveCount(4)
})

test('a block is drawn until the cursor is in it, and then it is lines of text', async ({ page, space }) => {
  await saveNote(page, space, 'a.md', lines(
    ...['# Title', ''],
    ...[':::tabs', '### Mac', 'brew', '', '### Windows', 'Use **winget** for it.', ':::', ''],
    ...[':::cards', '- [B](b.md): Read it', ':::', ''],
    `end${'\n\nMore.'.repeat(40)}`, // makes the page scrollable
  ))
  await openEditor(page, space, 'a.md')
  const editor = getEditor(page)
  await expect(page.locator('.cm-rendered .card')).toHaveText('BRead it')

  await page.getByRole('tab', { name: 'Windows' }).click()
  await expect(page.getByText('brew')).toBeHidden()
  const word = page.locator('.cm-rendered .tab strong')
  const title = page.locator('.cm-h1')
  const titleTop = (await title.boundingBox())!.y
  const wordBox = (await word.boundingBox())!
  await page.mouse.click(wordBox.x + 1, wordBox.y + 8) // word.click() could scroll
  await expect(editor).toContainText('Use **winget** for it.')
  await expect(page.getByText('brew')).toBeVisible()
  expect((await title.boundingBox())!.y).toBeCloseTo(titleTop, 0) // the page doesn't scroll
  await page.keyboard.type('new ')
  await expect(editor).toContainText('new')
  await expect(page.locator('.cm-rendered .card')).toBeVisible()

  await page.getByText('end', { exact: true }).click()
  await expect(page.locator('.cm-rendered .tab:visible')).toHaveText('Use new winget for it.')
  await page.keyboard.press('ArrowUp')
  await page.keyboard.press('ArrowUp')
  await expect(editor).toContainText(':::')
  await expect(page.locator('.cm-rendered .card')).toHaveCount(0)

  await page.getByRole('button', { name: 'Save' }).click()
  await expect(editor).toHaveCount(0)
  await expect(page.locator('.page .tab:visible')).toHaveText('Use new winget for it.')
  expect(await readNote(page, space, 'a.md')).toContain('\nUse new **winget** for it.\n')
})

test('the page stays where it is when the editor opens and closes', async ({ page, space, browser }) => {
  const parts = Array.from({ length: 30 }, (_, i) => lines(
    ...[`## Part ${i}`, '', 'Some words. '.repeat(40), '', 'Words by the code.', ''],
    ...['```yaml', 'a: 1', 'b: 2', '```', ''],
    ...[':::tabs', '### One', 'x', '### Two', 'long\n\n'.repeat(10), ':::', ''],
  ))
  await saveNote(page, space, 'a.md', `# A\n\n${parts.join('\n')}`)

  for (const screen of [page, await openPhone(browser)]) {
    await screen.goto(`/s/${space}/a`)
    const heading = screen.locator('.column :is(h2, .cm-heading)', { hasText: /^(## )?Part 17$/ })
    const getTop = async () => (await heading.boundingBox())?.y ?? 0
    for (const wantedTop of [100, 400]) {
      await heading.evaluate((element, top) => scrollBy(0, element.getBoundingClientRect().top - top), wantedTop)
      await screen.keyboard.press('e')
      await expect(getEditor(screen)).toBeFocused()
      await expect.poll(async () => Math.abs((await getTop()) - wantedTop)).toBeLessThan(40)
      await screen.keyboard.press('Escape')
      await expect(getEditor(screen)).toHaveCount(0)
      await expect.poll(async () => Math.abs((await getTop()) - wantedTop)).toBeLessThan(40)
    }
  }

  await page.getByText('Words by the code.').nth(17).dblclick({ position: { x: 2, y: 10 } })
  await page.keyboard.type('Here: ')
  await saveWithShortcut(page)
  expect((await readNote(page, space, 'a.md')).split('## Part ')[18]).toContain('\nHere: Words by the code.\n')
})

test('the page does not scroll when blocks open and close', async ({ page, space }) => {
  await saveNote(page, space, 'a.md', lines(
    ...['# A', '', 'Words.\n\n'.repeat(10), 'Words above.', '', ':::steps', '### One', 'First step.', '### Two', 'Second step.', ':::', ''],
    ...['Words between.', '', '```yaml', 'a: 1', '```', '', 'Words below.\n\n'.repeat(40)],
  ))
  await page.emulateMedia({ reducedMotion: 'reduce' }) // the text would still be moving
  await openEditor(page, space, 'a.md')
  const above = page.getByText('Words above.')
  const steps = page.getByText('Second step.')
  const between = page.getByText('Words between.')
  const fence = page.locator('.cm-fence').first()
  await page.evaluate(() => document.fonts.ready.then(() => undefined))
  // In its first frame, the editor scrolls to the cursor.
  await page.evaluate(() => new Promise((resolve) => requestAnimationFrame(() => requestAnimationFrame(resolve))))
  await above.evaluate((element) => scrollBy(0, element.getBoundingClientRect().top - 80))

  async function clickAndCompare(clicked: Locator, steady: Locator) {
    const topBefore = (await steady.boundingBox())!.y
    const { x, y } = (await clicked.boundingBox())!
    await page.mouse.click(x + 20, y + 10) // clicked.click() could scroll
    expect((await steady.boundingBox())!.y).toBeCloseTo(topBefore, 0)
  }

  // An opening block moves only what is below it. When it closes, the clicked line stays in place.
  await clickAndCompare(steps, above)
  await clickAndCompare(between, between)
  await clickAndCompare(steps, above)
  await clickAndCompare(fence, fence)

  // The same without the focus, when no block is open.
  await page.locator('header.bar').click({ position: { x: 400, y: 5 } })
  await expect(page.locator('.cm-block-open')).toHaveCount(0)
  await clickAndCompare(steps, above)
  await expect(page.locator('.cm-block-open')).toHaveCount(1)
})

test('code has the same colours and font while it is edited', async ({ page, space }) => {
  await saveNote(page, space, 'a.md', lines(
    ...['# A', '', '> ```yaml', '> name: "x" # why', '> ```', ''],
    ...['```yaml', 'amount: 12', '```'],
  ))
  await page.goto(`/s/${space}/a`)
  /** The styles of each coloured piece of code, except brackets and colons. */
  const getColours = (selector: string) => page.locator(selector).evaluateAll((pieces) => pieces
    .filter((piece) => /\w/.test(piece.textContent!))
    .map((piece) => {
      const { color, fontFamily, fontSize, fontStyle } = getComputedStyle(piece)
      return [piece.textContent!.trim(), color, fontFamily, fontSize, fontStyle].join(' ')
    }))
  await expect(page.locator('.page pre').first()).toBeVisible()
  const coloursWhileReading = await getColours('.page pre span')
  expect(coloursWhileReading).toHaveLength(5)
  expect(await page.evaluate(() => document.fonts.check('14px "JetBrains Mono Variable"'))).toBe(true)

  await page.keyboard.press('e')
  await expect(getEditor(page)).toBeFocused()
  expect(await getColours('.cm-code-line span[class]:not(.cm-label)')).toEqual(coloursWhileReading)

  await page.getByText('amount').click()
  await page.keyboard.press('End')
  await page.keyboard.type('\nenabled: true')
  await expect(page.locator('.cm-code-line .code-key').last()).toHaveText('enabled')
  await expect(page.locator('.cm-code-line .code-keyword')).toHaveText('true')
})

test('late colours change nothing but the code', async ({ page, space }) => {
  await saveNote(page, space, 'a.md', lines('# A', '', ':::details More', 'Inside', ':::', '', '```rust', 'let a = "b";', '```'))
  // The language loads only after a user action.
  let sendLanguage = () => {}
  const languageWanted = new Promise<void>((resolve) => (sendLanguage = resolve))
  await page.route(/assets\/rust-/, async (route) => {
    await languageWanted
    await route.continue()
  })

  await page.goto(`/s/${space}/a`)
  await page.getByText('More').click()
  await expect(page.locator('.page code')).toHaveText('let a = "b";')
  await expect(page.locator('.page .code-string')).toHaveCount(0)
  sendLanguage()
  await expect(page.locator('.page .code-string')).toHaveText('"b"')
  await expect(page.getByText('Inside')).toBeVisible()
})

test('a character that is written as a code shows as itself, except where the cursor is', async ({ page, space }) => {
  await saveNote(page, space, 'a.md', 'Tom &amp; Jerry&#xA0;\n\nend\n')
  await openEditor(page, space, 'a.md')
  await page.getByText('end').click()
  await expect(getEditor(page).locator('.cm-line').first()).toHaveText('Tom & Jerry\u00a0')
  await page.getByText('Jerry').click()
  await expect(getEditor(page).locator('.cm-line').first()).toHaveText('Tom &amp; Jerry&#xA0;')
})

test('another space opens from the sidebar with its own pages', async ({ page, space }) => {
  const otherSpace = `${space}-other`
  await page.request.post('/api/spaces', { data: { slug: otherSpace, name: `Other ${space}`, team: 'team' } })
  await saveNote(page, space, 'a.md', '# First\n')
  await saveNote(page, otherSpace, 'a.md', '# Second\n')

  await page.goto(`/s/${space}/a`)
  await expect(page.locator('.page h1')).toHaveText('First')
  const sidebar = page.locator('.side')
  await sidebar.getByRole('link', { name: `Other ${space}`, exact: true }).click()
  await expect(sidebar.getByText('Second')).toBeVisible()
  await expect(sidebar.getByText('First')).toHaveCount(0)

  await sidebar.getByText('Second').click()
  await expect(page.locator('.page h1')).toHaveText('Second')
  await page.goBack()
  await page.goBack()
  await expect(page.locator('.page h1')).toHaveText('First')
})

test('every block can be typed, and nothing gets in the way', async ({ page, space }) => {
  await saveNote(page, space, 'a.md', '')
  await openEditor(page, space, 'a.md')
  // Each line as typed. Enter ends a paragraph, or continues a quote or a list. A second Enter ends that.
  const typedLines = [
    ...['# Plan', ''],
    ...['> [!warning]', 'Back up first.', 'Really.', ''],
    ...[':::tabs', '### Mac', 'brew', '### Windows', 'winget', ':::', ''],
    ...[':::cards', '- [A page](b.md): Read it', '', ':::', ''],
    ...['| Name | Value |', '| --- | --- |', '| a | 1 |', ''],
    ...['```diagram', 'Browser -> Server: asks', '```', ''],
    ...['```js', 'if (a) {', 'b["c"]', '```', ''],
    '/etc/hosts',
  ]
  for (const line of typedLines) {
    await page.keyboard.type(line)
    await expect(page.locator('.cm-tooltip-autocomplete')).toHaveCount(0)
    await page.keyboard.press('Enter')
  }
  await saveWithShortcut(page)
  const expectedText = lines(
    ...['# Plan', ''],
    ...['> [!warning]', '> Back up first.', '>', '> Really.', ''],
    ...[':::tabs', '### Mac', 'brew', '', '### Windows', 'winget', '', ':::', ''],
    ...[':::cards', '- [A page](b.md): Read it', '', ':::', ''],
    ...['| Name | Value |', '| --- | --- |', '| a | 1 |', ''],
    ...['```diagram', 'Browser -> Server: asks', '```', ''],
    ...['```js', 'if (a) {', 'b["c"]', '```', ''],
    ...['/etc/hosts', '', ''],
  )
  expect(await readNote(page, space, 'a.md')).toBe(expectedText)
  await page.getByRole('button', { name: 'Done' }).click()
  await expect(page.locator('.page .callout-title')).toHaveText('Warning')
  await expect(page.locator('.page svg:visible', { hasText: 'Browser' })).toBeVisible()
})

test('diagrams and charts fill the screen, for reading and for editing', async ({ page, space }) => {
  const text = ['# Plan', '', '> ```diagram sequence', '> A -> B: asks', '> ```', '', '```chart', 'bar', 'x: 1', '```', '', 'end']
  await saveNote(page, space, 'a.md', lines(...text))
  await page.goto(`/s/${space}/a`)

  const dialog = page.locator('dialog.full-screen')
  const picture = dialog.locator('svg:visible')
  for (const name of ['diagram', 'chart']) {
    await page.locator(`figure.${name}`).click() // could be the first half of a double click
    await expect(dialog).toHaveCount(0)
    await page.locator(`figure.${name}`).getByTitle('Full screen').click()
    const { width, height } = (await picture.boundingBox())!
    expect(width).toBeGreaterThan(page.viewportSize()!.width * 0.9)
    expect(height).toBeGreaterThan(page.viewportSize()!.height * 0.7)
    await picture.click()
    expect((await picture.boundingBox())!.width).toBeGreaterThan(width * 2)
    await page.keyboard.press('Escape')
    await expect(dialog).toHaveCount(0)
  }

  await page.evaluate(() => {
    const showModal = HTMLDialogElement.prototype.showModal
    HTMLDialogElement.prototype.showModal = function () {
      document.body.dataset.openedDialogs = 'yes'
      showModal.call(this)
    }
  })
  await page.locator('figure.diagram').dblclick()
  const fullScreenButton = page.getByTitle('Full screen')
  await expect(fullScreenButton).toBeVisible()
  await expect(dialog).toHaveCount(0)

  await expect(page.locator('body[data-opened-dialogs]')).toHaveCount(0)
  await fullScreenButton.click()
  await page.keyboard.type('\nB -> -> C')
  await expect(dialog.getByText('Line 2')).toBeVisible()
  await expect(dialog.getByText('1 issue')).toBeVisible()
  for (let i = 0; i < '-> C'.length; i++) await page.keyboard.press('Backspace')
  await page.keyboard.type('Cleo')
  await expect(picture.getByText('Cleo').first()).toBeVisible()
  await expect(dialog.getByText('Line 2')).toHaveCount(0)

  await page.keyboard.press('Escape')
  await expect(dialog).toHaveCount(0)
  await expect(fullScreenButton).toBeVisible()
  await expect(page.locator('.cm-content')).toBeFocused()
  await saveWithShortcut(page)
  text.splice(4, 0, '> B -> Cleo')
  expect(await readNote(page, space, 'a.md')).toBe(lines(...text))
})

test('a table stays a table while it is edited, also while a column is added', async ({ page, space }) => {
  await saveNote(page, space, 'a.md', lines('# Title', '', '| Name | Kind |', '| --- | --: |', '| **Oak** | tree |', '| Rose | flower |', '', 'end'))
  await openEditor(page, space, 'a.md')
  const rows = page.locator('.cm-table > .cm-line')
  await page.getByText('tree').click()
  await expect(rows).toHaveCount(4)

  const getLefts = async (column: number) =>
    rows.evaluateAll((lines, column) => lines.map((line) => Math.round(line.children[column]!.getBoundingClientRect().left)), column)
  expect(new Set(await getLefts(1)).size).toBe(1)
  await page.keyboard.press('ArrowDown')
  await page.keyboard.press('Home')
  await page.keyboard.press('ArrowRight')
  await page.keyboard.type(' Red')
  await expect(rows.nth(3)).toHaveText('| Red Rose | flower |')

  // The header has one column more than the dashes until those are typed.
  await rows.nth(0).click()
  await page.keyboard.press('End')
  await page.keyboard.type(' Price |')
  await expect(page.getByText('has 3 columns, but the line with the dashes has 2')).toBeVisible()
  await expect(rows).toHaveCount(4)
  await rows.nth(1).click()
  await page.keyboard.press('End')
  await page.keyboard.type(' --- |')
  await expect(page.getByText('the line with the dashes has')).toHaveCount(0)
  await page.getByText('end', { exact: true }).click()
  await expect(page.locator('.cm-rendered th')).toHaveText(['Name', 'Kind', 'Price'])
})

test('a long text in a table wraps below its own first line', async ({ page, space }) => {
  const words = 'many words that need more than one line '.repeat(6).trim()
  await saveNote(page, space, 'a.md', lines('# Title', '', '| Name | About |', '| --- | --- |', `| Oak | ${words} |`))
  await openEditor(page, space, 'a.md')
  await page.getByText('Oak').click()
  const textLefts = await page.locator('.cm-cell', { hasText: 'many words' }).evaluate((cell) => {
    const range = document.createRange()
    range.selectNodeContents([...cell.childNodes].find((node) => node.textContent!.startsWith('many'))!)
    // The space at the end of each line has its own box.
    return [...range.getClientRects()].filter(({ width }) => width > 20).map(({ left }) => Math.round(left))
  })
  expect(textLefts.length).toBeGreaterThan(1)
  expect(new Set(textLefts).size).toBe(1)
})

test('nothing moves when a page is opened for editing', async ({ page, space }) => {
  await saveNote(page, space, 'a.md', lines(
    ...['---', 'order: 1', '---', '# Title', '', 'Some `code` and **bold** words', '', '## Part', '', '- first', '- second', '  - third', ''],
    ...['1. fourth', '', '> quoted', '', '> [!TIP]', '> tipped', '', '### Deeper', '', '```js', 'x = 1', '```', ''],
    ...['|cell|', '|-|', '', ':::tabs', '### Mac', 'brewed', ':::', '', '```diagram', 'A -> B', '```', '', 'last words'],
  ))
  await page.goto(`/s/${space}/a`)
  const texts = ['Title', 'Some', 'Part', 'second', 'third', 'fourth', 'quoted', 'tipped', 'Deeper', 'cell', 'brewed', 'last words']
  const getTops = async (container: string) => {
    const root = page.locator(container)
    return Promise.all(texts.map(async (text) => (await root.getByText(text).last().boundingBox())!.y))
  }
  await expect(page.locator('.column .page')).toContainText('last words')
  const topsBefore = await getTops('.column .page')
  await page.getByRole('button', { name: 'Edit', exact: true }).click()
  await expect(getEditor(page)).toBeVisible()
  const distances = (await getTops('.cm-content')).map((top, index) => Math.abs(top - topsBefore[index]!))
  expect(distances.filter((distance) => distance > 4.5)).toEqual([])
})

test('words typed right before a table stay', async ({ page, space }) => {
  // CodeMirror drops them without the patch in web/patches.
  await saveNote(page, space, 'a.md', 'Before\n|a|\n|-|\n|b|')
  await openEditor(page, space, 'a.md')
  await page.keyboard.press('End')
  await page.keyboard.type(' the table')
  await saveWithShortcut(page)
  expect(await readNote(page, space, 'a.md')).toBe('Before the table\n|a|\n|-|\n|b|')
})

test('text stays where it is when the cursor goes in, and looks the same once it is saved', async ({ page, space }) => {
  const words = 'words that go on and on '.repeat(6).trim()
  await saveNote(page, space, 'a.md', lines('# Title', '', words, 'next **line', 'last** line', '', `- ${words}`, '  more', '', 'end'))
  await openEditor(page, space, 'a.md')
  // Relative to the title, because the page slides in when it opens.
  const getTops = async () => page.locator('.cm-line').evaluateAll((all) => {
    const [titleTop = 0, ...tops] = all.map((line) => line.getBoundingClientRect().top)
    return tops.map((top) => (top - titleTop).toFixed(1)) // during the animation, 42.5 is also 42.4999
  })
  const topsBefore = await getTops()
  await page.getByText('next').click()
  expect(await getTops()).toEqual(topsBefore)
  await page.getByText('more').click()
  expect(await getTops()).toEqual(topsBefore)

  // Backspace deletes a hidden line break like a space.
  const item = page.getByText('more')
  await item.click({ position: { x: 40, y: (await item.boundingBox())!.height - 8 } }) // its last line
  await page.keyboard.press('End')
  await page.keyboard.press('Control+ArrowLeft')
  await page.keyboard.press('Backspace')
  await page.keyboard.press('Control+End')
  await page.keyboard.press('Enter')
  await page.keyboard.type('one')
  await page.keyboard.press('Shift+Enter')
  await page.keyboard.type('two')
  await page.getByText('end', { exact: true }).click()
  await page.keyboard.press('ArrowUp')
  await page.keyboard.type('between')
  await saveWithShortcut(page)
  expect(await readNote(page, space, 'a.md')).toBe(lines(
    ...['# Title', '', words, 'next **line', 'last** line', '', `- ${words}more`, '', 'between', '', 'end', '', 'one\\', 'two'],
  ))
  await page.getByRole('button', { name: 'Done' }).click()
  await expect(page.locator('.column .page > p')).toHaveCount(4)
})

test('lists go on, and end after an empty item', async ({ page, space }) => {
  await saveNote(page, space, 'a.md', '')
  await openEditor(page, space, 'a.md')
  await page.keyboard.type('- one')
  await page.keyboard.press('Enter')
  await page.keyboard.type('two')
  await page.keyboard.press('Enter')
  await page.keyboard.press('Enter')
  await page.keyboard.type('after')
  await saveWithShortcut(page)
  expect(await readNote(page, space, 'a.md')).toBe('- one\n- two\n\nafter')
})

test('tabs, cards and links while reading', async ({ page, space }) => {
  await saveNote(page, space, 'a.md', lines(
    ...['[there](b.md#deep)', ''],
    ...[':::tabs', '### Mac', 'brew', '### Windows', 'winget', ':::', ''],
    ...[':::tabs', '### Windows', 'exe', '### Mac', 'dmg', ':::'],
  ))
  await saveNote(page, space, 'b.md', lines(
    ...[':::tabs', '### A', 'a', '### B', '#### Deep', 'found', ':::', ''],
    ...[':::cards', '- [Back](a.md): To the start', ':::'],
  ))
  await page.goto(`/s/${space}/a`)
  await expect(page.getByText('brew')).toBeVisible()
  await page.getByRole('tab', { name: 'Windows' }).first().click()
  await expect(page.getByText('winget')).toBeVisible()
  await expect(page.getByText('exe')).toBeVisible()
  await expect(page.getByText('dmg')).toBeHidden()
  await page.getByRole('link', { name: 'there' }).click()
  await expect(page.getByText('found')).toBeVisible()
  await page.locator('a.card').click()
  await expect(page).toHaveURL(new RegExp(`/s/${space}/a$`))
})

test('a pasted picture is uploaded and shown', async ({ page, space }) => {
  await saveNote(page, space, 'guides/a.md', 'x\n\n')
  await openEditor(page, space, 'guides/a.md')
  await page.keyboard.press('Control+End')
  await getEditor(page).evaluate(async (target) => {
    const canvas = Object.assign(document.createElement('canvas'), { width: 40, height: 30 })
    canvas.getContext('2d')!.fillRect(0, 0, 40, 30)
    const picture = await new Promise<Blob>((resolve) => canvas.toBlob((blob) => resolve(blob!)))
    const clipboardData = new DataTransfer()
    clipboardData.items.add(new File([picture], 'quest board.png', { type: 'image/png' }))
    target.dispatchEvent(new ClipboardEvent('paste', { clipboardData, bubbles: true, cancelable: true }))
  })
  await expect(page.locator('.cm-picture')).toBeVisible()
  await expect
    .poll(() => page.locator('.cm-picture').evaluate((image: HTMLImageElement) => image.naturalWidth))
    .toBe(40)
  await saveWithShortcut(page)
  expect(await readNote(page, space, 'guides/a.md')).toBe('x\n\n![quest board](_assets/quest-board.png)')
})

test('a page can be saved while a picture is still on its way', async ({ page, space }) => {
  await saveNote(page, space, 'a.md', 'x\n\n')
  let finishUpload = () => {}
  const isUploadAllowed = new Promise<void>((resolve) => (finishUpload = resolve))
  await page.route('**/files/**', async (route) => {
    if (route.request().method() === 'POST') await isUploadAllowed
    await route.continue()
  })

  await openEditor(page, space, 'a.md')
  await page.keyboard.press('Control+End')
  await getEditor(page).evaluate((target) => {
    const clipboardData = new DataTransfer()
    for (const name of ['one.png', 'two.png']) clipboardData.items.add(new File(['x'], name, { type: 'image/png' }))
    target.dispatchEvent(new ClipboardEvent('paste', { clipboardData, bubbles: true, cancelable: true }))
  })
  await expect(getEditor(page)).toContainText('Sending two.png')
  await page.keyboard.type('y')
  await saveWithShortcut(page)
  expect(await readNote(page, space, 'a.md')).toBe('x\n\n\ny')

  // Save and close waits for uploads.
  await page.keyboard.type('z')
  await page.getByRole('button', { name: 'Save', exact: true }).click()
  finishUpload()
  await expect(getEditor(page)).toHaveCount(0)
  expect(await readNote(page, space, 'a.md')).toBe('x\n\n![one](_assets/one.png)\n![two](_assets/two.png)yz')
})

test('two people edit one page', async ({ page, space, browser }) => {
  await saveNote(page, space, 'a.md', 'one\n\ntwo\n\nthree')
  const other = await openSecondBrowser(browser)
  await openEditor(page, space, 'a.md')
  await openEditor(other, space, 'a.md')

  // Changes on different lines are merged, and the cursor stays in place.
  await page.keyboard.press('Control+End')
  await page.keyboard.type(' from me')
  await other.keyboard.press('Control+Home')
  await other.keyboard.type('From them: ')
  await saveWithShortcut(other)
  await expect(getEditor(page)).toContainText('From them: one')
  await page.keyboard.type('!')
  await saveWithShortcut(page)
  expect(await readNote(page, space, 'a.md')).toBe('From them: one\n\ntwo\n\nthree from me!')
  await expect(getEditor(other)).toContainText('three from me!')

  // On the same lines, the second user chooses for each place.
  await other.keyboard.type('Really ')
  await other.keyboard.press('Control+End')
  await other.keyboard.type(' (other)')
  await page.keyboard.type('?')
  await page.keyboard.press('Control+Home')
  await page.keyboard.type('Oh. ')
  await saveWithShortcut(other)
  await page.keyboard.press('Control+s')
  await expect(page.getByText('Conflicting changes')).toBeVisible()
  const saveButton = page.getByRole('alert').getByRole('button', { name: 'Save' })
  await expect(saveButton).toBeDisabled()
  await page.getByRole('radiogroup', { name: 'Place 1' }).getByText('Theirs').click()
  await page.getByText('Keep both, yours first').last().click()
  await saveButton.click()
  await expect
    .poll(() => readNote(page, space, 'a.md'))
    .toBe('From them: Really one\n\ntwo\n\nthree from me!?\nthree from me! (other)')
  await other.context().close()
})

test('unsaved changes survive closing the browser', async ({ page, space }) => {
  await saveNote(page, space, 'a.md', 'first\n\nold')
  await openEditor(page, space, 'a.md')
  await page.keyboard.press('Control+End')
  await page.keyboard.type(' and new')
  await expect(page.locator('.save-bar')).toContainText('Not saved')
  await saveNote(page, space, 'a.md', 'First\n\nold', 1)
  page.on('dialog', (dialog) => void dialog.accept())
  await page.goto('/')
  await page.goto(`/s/${space}/a`)
  await expect(getEditor(page)).toContainText('old and new')
  await saveWithShortcut(page)
  expect(await readNote(page, space, 'a.md')).toBe('First\n\nold and new')
})

test('unsaved changes move with their folder', async ({ page, space }) => {
  await saveNote(page, space, 'guides/a.md', '# A\n\nold')
  await openEditor(page, space, 'guides/a')
  await page.keyboard.press('Control+End')
  await page.keyboard.type(' and new')
  await expect(page.locator('.save-bar')).toContainText('Not saved')

  await page.locator('.tree .side-row', { hasText: 'guides' }).click({ button: 'right' })
  await chooseInMenu(page, 'Move or rename')
  await page.getByLabel('New path').fill('help')
  await page.getByRole('button', { name: 'Move', exact: true }).click()
  await expect(page).toHaveURL(/help\/a$/)
  await expect(getEditor(page)).toContainText('old and new')
  await saveWithShortcut(page)
  expect(await readNote(page, space, 'help/a.md')).toBe('# A\n\nold and new')
})

test('the buttons to save have their names on every computer', async ({ page, space }) => {
  await saveNote(page, space, 'a.md', 'x')
  await openEditor(page, space, 'a')
  await page.keyboard.type('y')
  for (const width of [1400, 1000, 830]) {
    await page.setViewportSize({ width, height: 800 })
    await expect(page.locator('.save-bar').getByText('Cancel')).toBeVisible()
    await expect(page.locator('.save-bar').getByText('Save', { exact: true })).toBeVisible()
  }
})

test('search, history, comments and moving', async ({ page, space }) => {
  await saveNote(page, space, 'a.md', '# Küldetések\n\nA játékosok küldetéseket kapnak.')
  await saveNote(page, space, 'b.md', '[q](a.md)')
  await page.goto(`/s/${space}/b`)
  await expect(page.locator('.page')).toBeVisible()
  await page.keyboard.press('Control+k')
  await expect(page.locator('.search .preview')).toContainText('q')
  await page.getByRole('searchbox').fill('kuldetes')
  await expect(page.locator('.search mark').first()).toBeVisible()
  await page.keyboard.press('Enter')
  await expect(page).toHaveURL(/a$/)

  await page.getByRole('button', { name: 'Comments' }).click()
  await page.getByRole('textbox', { name: 'Comment' }).fill('Is this **right**?')
  await page.getByRole('button', { name: 'Comment', exact: true }).dblclick()
  await expect(page.locator('.comment strong').last()).toHaveText('right')
  await expect(page.locator('.comment')).toHaveCount(1)
  await expect(page.getByRole('button', { name: 'Comments (1)' })).toBeVisible()
  await saveNote(page, space, 'long.md', 'line\n\n'.repeat(200))
  await page.goto(`/s/${space}/long`)
  await page.getByRole('button', { name: 'Comments' }).click()
  await page.mouse.move(600, 400)
  await page.mouse.wheel(0, 3000)
  await expect.poll(() => page.evaluate(() => scrollY)).toBeGreaterThan(2000)
  await expect(page.getByRole('textbox', { name: 'Comment' })).toBeInViewport()
  await page.goto(`/s/${space}/a`)

  await page.getByRole('button', { name: 'More', exact: true }).click()
  await page.getByRole('menuitem', { name: 'Move or rename' }).click()
  await page.getByLabel('New path').fill('play/quests')
  await page.getByRole('button', { name: 'Move', exact: true }).click()
  await expect(page).toHaveURL(/play\/quests$/)
  expect(await readNote(page, space, 'b.md')).toBe('[q](play/quests.md)')

  await page.getByRole('button', { name: 'History' }).click()
  await expect(page.locator('.versions li')).toHaveCount(2)
  await page.locator('.versions button').last().click()
  await expect(page.locator('.diff .added')).toContainText('Küldetések')
})

const LOGO = '<svg xmlns="http://www.w3.org/2000/svg" width="40" height="40"><circle cx="20" cy="20" r="20"/></svg>'

test('publishing a site', async ({ page, space, browser }) => {
  await saveNote(page, space, 'index.md', lines(
    ...['# Home', ''],
    ...[':::tabs', '### Mac', 'brew', '### Windows', 'winget {{ 1 + 1 }} <player>', ':::', ''],
    '[Guide](guides/a.md)',
  ))
  await saveNote(page, space, 'guides/a.md', lines('# Guide', '', '```chart', 'bar', 'A: 1', 'B: 2', '```'))
  await page.goto(`/s/${space}/-/settings#sites`)
  await page.getByRole('button', { name: 'Publish a site' }).click()
  await page.getByLabel('Title').fill('Our docs')
  await choose(page, 'Visibility', 'Public')
  await page.getByRole('button', { name: 'Folder', exact: true }).click()
  await page.getByLabel('Name', { exact: true }).fill('Handbook')
  const iconChooser = page.waitForEvent('filechooser')
  await page.getByRole('button', { name: 'Choose icon' }).click()
  await (await iconChooser).setFiles({ name: 'our icon.svg', mimeType: 'image/svg+xml', buffer: Buffer.from(LOGO) })
  await expect(page.getByRole('img', { name: 'The icon' })).toBeVisible()
  await page.getByLabel('Light background').fill('#f0f8ff')
  await page.getByLabel('Social links').fill('https://github.com/us\nhttps://git.example.com')
  await page.getByLabel('Footer').fill('© Us')
  await page.getByRole('button', { name: 'Publish', exact: true }).click()
  await expect(page.getByText(/(Queued|Building)…/)).toBeVisible()
  await expect(page.locator('a.address')).toHaveCount(0)
  await expect(page.getByText(/Published (just|\d)/)).toBeVisible({ timeout: 45_000 })
  await expect(page.locator('a.address')).toBeVisible()

  const visitorContext = await browser.newContext() // not signed in
  const visitor = await visitorContext.newPage()
  const errors: string[] = []
  visitor.on('console', (message) => {
    if (message.type() === 'error') errors.push(`${message.text()} ${message.location().url}`)
  })
  // The titles of tabs are in the HTML, before any script runs.
  const siteResponse = await visitor.request.get(`/sites/${space}/`)
  expect(await siteResponse.text()).toContain('>Windows</button>')
  await visitor.goto(`/sites/${space}/`)
  await expect(visitor.getByRole('heading', { name: 'Home' })).toBeVisible()
  await visitor.getByRole('tab', { name: 'Windows' }).click()
  await expect(visitor.getByText('winget {{ 1 + 1 }} <player>')).toBeVisible()
  await visitor.getByRole('link', { name: 'Guide' }).last().click()
  await expect(visitor.getByRole('heading', { name: 'Guide', level: 1 })).toBeVisible()
  await visitor.locator('.chart svg:visible').click()
  await expect(visitor.locator('dialog.full-screen svg:visible')).toBeVisible()
  await visitor.getByRole('button', { name: 'Close' }).click()
  await expect(visitor.locator('dialog.full-screen')).toHaveCount(0)
  await expect(visitor.locator('body')).toHaveCSS('background-color', 'rgb(240, 248, 255)')
  await expect(visitor.locator('.VPNavBarTitle img')).toHaveJSProperty('naturalWidth', 40)
  await expect(visitor.locator('.VPNavBarSocialLinks a')).toHaveCount(2)
  await expect(visitor.getByText('© Us')).toBeVisible()
  await expect(visitor.locator('.VPNavBarMenuLink.active')).toHaveText('Handbook')
  await visitor.keyboard.press('Control+k')
  await visitor.locator('.search-input').fill('guide')
  await expect(visitor.locator('.VPLocalSearchBox .result').first()).toContainText('Guide')
  await visitor.keyboard.press('Escape')
  await visitor.goto(`/sites/${space}/guides/a`) // without .html
  await expect(visitor.getByRole('heading', { name: 'Guide', level: 1 })).toBeVisible()
  expect(errors).toEqual([])

  await page.getByRole('button', { name: 'Edit' }).last().click()
  await choose(page, 'Visibility', 'People with access to this space')
  await page.getByRole('button', { name: 'Save and publish' }).click()
  await expect.poll(async () => (await visitor.request.get(`/sites/${space}/`)).status()).toBe(404)
  await visitorContext.close()
})

test('publishing again from a page', async ({ page, space }) => {
  await saveNote(page, space, 'home.md', '# Home')
  await saveNote(page, space, 'guides/a.md', '# A')
  for (const [folder, title] of [['', 'All docs'], ['guides', 'Only guides']]) {
    const site = { slug: `${space}-${folder || 'all'}`, folder, target: '', isPublic: false, settings: { title } }
    expect((await page.request.post(`/api/spaces/${space}/sites`, { data: site })).ok()).toBe(true)
  }
  const dialog = page.getByRole('dialog', { name: 'Sites' })
  const unpublishedChanges = page.locator('.facts').getByRole('button', { name: 'Unpublished changes' })
  function getSite(title: string) {
    return dialog.getByRole('listitem').filter({ hasText: title })
  }

  await page.goto(`/s/${space}/home`)
  await page.locator('.space', { hasText: space }).click({ button: 'right' })
  await chooseInMenu(page, 'Sites')
  await expect(dialog.getByText('Up to date')).toHaveCount(2, { timeout: 45_000 })
  await expect(dialog.getByRole('button', { name: /Publish/ })).toHaveCount(0)
  await page.keyboard.press('Escape')
  await expect(dialog).toHaveCount(0)

  await saveNote(page, space, 'home.md', '# Home\n\nNew text', 1)
  await expect(unpublishedChanges).toBeVisible()
  await page.locator('.tree').getByText('guides').click()
  await page.locator('.tree').getByText('A', { exact: true }).click()
  await expect(page.locator('.page h1')).toHaveText('A')
  await expect(unpublishedChanges).toHaveCount(0)

  await saveNote(page, space, 'guides/a.md', '# A\n\nNew text', 1)
  await unpublishedChanges.click()
  await expect(getSite('All docs')).toContainText('2 unpublished changes')
  await expect(getSite('Only guides')).toContainText('1 unpublished change ')
  await getSite('Only guides').getByRole('button', { name: 'Publish again' }).click()
  await expect(getSite('Only guides')).toContainText('Up to date', { timeout: 45_000 })
  await expect(getSite('All docs')).toContainText('2 unpublished changes')
  await getSite('All docs').getByRole('button', { name: 'Publish again' }).click()
  await expect(getSite('All docs')).toContainText('Up to date', { timeout: 45_000 })
  await dialog.getByRole('button', { name: 'Close' }).click()
  await expect(page.locator('.page')).toContainText('New text')
  await expect(unpublishedChanges).toHaveCount(0)
})

test('a site with a landing page', async ({ page, space }) => {
  await saveNote(page, space, 'Quests/index.md', '# Side quests')
  await saveNote(page, space, 'Quests/start.md', lines('# First steps', '', ':::tabs', '### A', 'one', '### B', 'two', ':::'))
  await saveNote(page, space, 'Levels/start.md', lines('# Levels', '', ':::tabs', '### A', 'three', '### B', 'four', ':::'))
  await page.goto(`/s/${space}/-/settings#sites`)
  await page.getByRole('button', { name: 'Publish a site' }).click()
  await page.getByLabel('Show a landing page').check()

  const cards = page.locator('.items li')
  await expect(cards).toHaveCount(2)
  await page.getByLabel('Headline').fill('Our plugins')
  await page.getByRole('textbox', { name: /^Text/ }).fill('Get them at [Modrinth](https://modrinth.com).')
  const questsCard = cards.filter({ has: page.getByRole('button', { name: 'Folder: Quests' }) })
  await questsCard.getByLabel('Description').fill('For players who like tasks')
  const pictureChooser = page.waitForEvent('filechooser')
  await questsCard.getByRole('button', { name: 'Choose picture' }).click()
  await (await pictureChooser).setFiles({ name: 'q.svg', mimeType: 'image/svg+xml', buffer: Buffer.from(LOGO) })
  await expect(questsCard.getByRole('img')).toBeVisible()
  await page.getByRole('button', { name: 'Publish', exact: true }).click()
  await expect(page.getByText(/Published (just|\d)/)).toBeVisible({ timeout: 45_000 })

  await page.getByRole('button', { name: 'Edit' }).last().click()
  await expect(page.getByLabel('Headline')).toHaveValue('Our plugins')
  await expect(questsCard.getByLabel('Description')).toHaveValue('For players who like tasks')

  await page.goto(`/sites/${space}/`)
  await expect(page.getByRole('heading', { name: 'Our plugins', level: 1 })).toBeVisible()
  await expect(page.getByRole('link', { name: 'Modrinth' })).toHaveAttribute('href', 'https://modrinth.com')
  await expect(page.locator('.VPSidebar')).toHaveCount(0)
  const card = page.locator('a.card', { hasText: 'Side quests' })
  await expect(card).toContainText('For players who like tasks')
  await expect(card.locator('img')).toHaveJSProperty('naturalWidth', 40)
  await card.click()
  await expect(page.getByRole('heading', { name: 'First steps', level: 1 })).toBeVisible()

  await page.getByRole('tab', { name: 'B' }).click()
  await expect(page.getByText('two')).toBeVisible()
  await page.locator('.VPSidebar').getByRole('link', { name: 'Levels' }).click()
  await expect(page.getByText('four')).toBeVisible()
  await page.reload()
  await expect(page.getByText('four')).toBeVisible()
})

test('choosing the generator of a site', async ({ page, space }) => {
  await saveNote(page, space, 'index.md', '# Home')
  await page.goto(`/s/${space}/-/settings#sites`)
  await page.getByRole('button', { name: 'Publish a site' }).click()
  await expect(page.getByLabel('Generator')).toHaveText('VitePress')
  await choose(page, 'Generator', 'Tiny')
  await page.getByRole('button', { name: 'Publish', exact: true }).click()
  await expect(page.getByText(/Published (just|\d)/)).toBeVisible({ timeout: 40_000 })
  await page.getByRole('button', { name: 'Edit' }).last().click()
  await expect(page.getByLabel('Generator')).toHaveText('Tiny')

  await page.goto(`/sites/${space}/`)
  await expect(page.getByRole('heading', { name: 'Home', level: 1 })).toBeVisible()
  await expect(page.locator('.VPContent')).toHaveCount(0)
})

test('publishing to another place', async ({ page, space }) => {
  await saveNote(page, space, 'index.md', '# Home')
  await page.goto(`/s/${space}/-/settings#sites`)
  await page.getByRole('button', { name: 'Publish a site' }).click()
  await choose(page, 'Target', 'www')
  await expect(page.getByText('Sites at www are public.')).toBeVisible()
  await expect(page.getByLabel('Visibility')).toHaveCount(0)
  await page.getByRole('button', { name: 'Publish', exact: true }).click()
  await expect(page.getByText(/Published (just|\d)/)).toBeVisible({ timeout: 40_000 })
  await expect(page.locator('a.address')).toHaveAttribute('href', `https://example.com/${space}/`)
  await page.getByRole('button', { name: 'Unpublish' }).click()
  await page.getByRole('dialog').getByRole('button', { name: 'Unpublish' }).click()
  await expect(page.getByText('No sites yet.')).toBeVisible()
})

test('exporting to Word, plain and with a template', async ({ page, space }, info) => {
  await saveNote(page, space, 'a.md', '---\nclient: Alma Bank\n---\n# Üzemeltetés\n\nText')
  async function exportPage() {
    await page.getByRole('button', { name: 'More', exact: true }).click()
    await page.getByRole('menuitem', { name: 'Export to Word' }).click()
  }

  await page.goto(`/s/${space}/a`)
  const [plainDocument] = await Promise.all([page.waitForEvent('download'), exportPage()])
  expect(plainDocument.suggestedFilename()).toBe('Üzemeltetés v1.docx')

  const templateResponse = await page.request.get('/api/templates/built-in')
  const name = `ISO ${info.workerIndex}`
  await page.goto('/teams/team#templates')
  await page.getByLabel('Template file').setInputFiles({
    name: `${name}.docx`,
    mimeType: 'application/octet-stream',
    buffer: await templateResponse.body(),
  })
  await page.getByRole('button', { name: 'Add', exact: true }).click()
  await expect(page.locator('li', { hasText: name })).toBeVisible()

  await page.goto(`/s/${space}/a`)
  await exportPage()
  await choose(page, 'Template', name)
  const [templateDocument] = await Promise.all([
    page.waitForEvent('download'),
    page.getByRole('button', { name: 'Continue' }).click(),
  ])
  expect(templateDocument.suggestedFilename()).toBe('Üzemeltetés v1.docx')
})

async function createPhoto(page: Page) {
  const content = await page.evaluate(() => {
    const canvas = Object.assign(document.createElement('canvas'), { width: 900, height: 500 })
    canvas.getContext('2d')!.fillRect(0, 0, 900, 500)
    return canvas.toDataURL('image/png').split(',')[1]!
  })
  return { name: 'photo.png', mimeType: 'image/png', buffer: Buffer.from(content, 'base64') }
}

test('an administrator adds and removes another one', async ({ page, browser, space }) => {
  const answer = await page.request.post('/api/teams/team/invites', { data: { isOwner: false } })
  const { invite } = (await answer.json()) as { invite: string }
  const email = `${space}@example.com`
  const visitor = await browser.newContext()
  const account = { name: `Ada ${space}`, email, password: 'long enough for a test', invite }
  expect((await visitor.request.post('/api/accounts', { data: account })).ok()).toBe(true)
  await visitor.close()

  await page.goto('/organisation#administrators')
  await expect(page.locator('.rows .row')).toHaveCount(1)
  await expect(page.getByRole('button', { name: 'Remove' })).toHaveCount(0)
  await page.getByRole('button', { name: 'Add administrator' }).click()
  await page.getByLabel('Email address').fill(email)
  await page.getByRole('button', { name: 'Add', exact: true }).click()

  const row = page.locator('.rows .row', { hasText: email })
  await expect(row).toBeVisible()
  await row.getByRole('button', { name: 'Remove' }).click()
  await page.getByRole('dialog').getByRole('button', { name: 'Remove' }).click()
  await expect(row).toHaveCount(0)
})

test('pictures of a person and of the organisation', async ({ page, space }) => {
  await page.goto('/account')
  await page.getByLabel('Picture').setInputFiles(await createPhoto(page))
  await expect(page.locator('.picker img')).toBeVisible()
  const pictureSize = await page.locator('.picker img').evaluate(async (image: HTMLImageElement) => {
    await image.decode()
    return { width: image.naturalWidth, height: image.naturalHeight }
  })
  expect(pictureSize).toEqual({ width: 256, height: 256 })

  await page.goto('/')
  await page.getByRole('button', { name: 'Your account' }).click()
  await page.getByRole('menuitem', { name: 'Organisation settings' }).click()
  await page.getByLabel('Name').fill('Alma Ltd')
  await page.getByRole('button', { name: 'Save' }).click()
  await expect(page.getByText('Saved.')).toBeVisible()
  await page.goto(`/s/${space}/`)
  await expect(page.locator('.side .head')).toContainText('Alma Ltd')
  await expect(page.getByRole('button', { name: 'Your account' }).locator('img')).toBeVisible()
  await page.request.put('/api/organisation', { data: { name: '' } })
  await page.request.delete('/api/me/picture')
})

test('a team with its own picture', async ({ page, space }) => {
  const sidebarLogo = page.locator('.side .head img')
  await page.goto('/teams/team#general')
  await page.getByLabel('Picture').setInputFiles(await createPhoto(page))
  await expect(page.locator('.picker img')).toHaveAttribute('src', /^\/api\/pictures\//)
  await page.goto('/')
  await expect(sidebarLogo).toHaveAttribute('src', /^\/api\/pictures\//)

  await page.goto(`/s/${space}/-/settings#sites`)
  await page.getByRole('button', { name: 'Publish a site' }).click()
  await expect(page.locator('form img')).toHaveAttribute('src', /^\/api\/pictures\//)

  const iconChooser = page.waitForEvent('filechooser')
  await page.getByRole('button', { name: 'Choose icon' }).click()
  await (await iconChooser).setFiles({ ...(await createPhoto(page)), name: 'wide.jpg' })
  const icon = page.getByRole('img', { name: 'The icon' })
  await expect(icon).toHaveAttribute('src', /wide\.png$/)
  // The icon has the whole photo, with transparent edges above and below it.
  const pixels = await icon.evaluate(async (image: HTMLImageElement) => {
    await image.decode()
    const context = Object.assign(document.createElement('canvas'), { width: 256, height: 256 }).getContext('2d')!
    context.drawImage(image, 0, 0)
    const getOpacity = (x: number, y: number) => context.getImageData(x, y, 1, 1).data[3]
    return { width: image.naturalWidth, height: image.naturalHeight, top: getOpacity(128, 5), left: getOpacity(1, 128) }
  })
  expect(pixels).toEqual({ width: 256, height: 256, top: 0, left: 255 })

  await page.goto('/teams/team#general')
  await page.getByRole('button', { name: 'Remove' }).click()
  await expect(page.getByRole('button', { name: 'Add picture' })).toBeVisible()
  await page.goto('/')
  await expect(sidebarLogo).toHaveAttribute('src', '/icons/192.png')
})

test('browsers can install the web app', async ({ page }) => {
  await page.goto('/')
  const devTools = await page.context().newCDPSession(page)
  const { errors, data } = await devTools.send('Page.getAppManifest')
  expect(errors).toEqual([])
  expect(JSON.parse(data!)).toMatchObject({ start_url: '/', display: 'standalone' })
  const { installabilityErrors } = await devTools.send('Page.getInstallabilityErrors')
  // Tests run in a private window, where apps can't be installed.
  expect(installabilityErrors.filter(({ errorId }) => errorId !== 'in-incognito')).toEqual([])

  const themeColour = page.locator('meta[name=theme-color]')
  await expect(themeColour).toHaveAttribute('content', '#fff')
  await page.evaluate(() => localStorage.setItem('theme', 'dark'))
  await page.reload()
  await expect(themeColour).toHaveAttribute('content', '#1a1c22')
})

test('formatted text becomes markdown when it is pasted', async ({ page, space }) => {
  await saveNote(page, space, 'a.md', '')
  await openEditor(page, space, 'a.md')
  /** A paragraph that is a list item in Word. */
  function wordItem(level: number, marker: string, text: string) {
    return (
      `<p class=MsoListParagraph style='margin-left:${level}in;mso-list:l0 level${level} lfo1'>` +
      `<![if !supportLists]><span style='mso-list:Ignore'>${marker}<span>&nbsp;&nbsp; </span></span><![endif]>${text}</p>`
    )
  }

  const cases = [
    {
      from: 'Word',
      html: [
        '<html><head><style>p {}</style></head><body><!--StartFragment-->',
        '<h1><b>Mentési\nrend</b><o:p></o:p></h1>',
        '<p class=MsoNormal><b>Every </b><b>hour</b>, and <i>never</i>&nbsp;later.<o:p></o:p></p>\n      ',
        wordItem(1, '·', 'one'),
        wordItem(2, 'o', 'inner'),
        wordItem(1, '·', 'two'),
        wordItem(1, '1.', 'first'),
        wordItem(1, '2.', 'second'),
        '<!--EndFragment--></body></html>',
      ],
      markdown: [
        '# Mentési rend\n\n**Every hour**, and *never* later.\n\n',
        '- one\n  - inner\n- two\n\n1. first\n2. second',
      ],
    },
    {
      from: 'Excel',
      html: [
        '<table><col width=64><tr><td>Name</td><td>a|b</td><td></td></tr>',
        '<tr><td>x</td><td align=right>1 200</td><td></td></tr></table>',
      ],
      markdown: ['| Name | a\\|b |\n| --- | --- |\n| x | 1 200 |'],
    },
    {
      from: 'a Word table',
      html: [
        '<table><tr><td colspan=2><p><b>Both</b></p></td><td><p><b>C</b></p></td></tr>',
        '<tr><td rowspan=2><p>1</p></td><td><p>2</p><p>two</p></td><td>3</td></tr>',
        '<tr><td>4</td><td>5</td></tr></table>',
      ],
      markdown: ['| Both |  | C |\n| --- | --- | --- |\n| 1 | 2 two | 3 |\n|  | 4 | 5 |'],
    },
    {
      from: 'Google Docs',
      html: [
        '<meta charset="utf-8"><b style="font-weight:normal;" id="docs-internal-guid-1">',
        '<p><span style="font-weight:700">Bold</span><span style="font-weight:400"> and </span>',
        '<span style="font-style:italic">slanted</span></p>',
        '<ul><li role="checkbox" aria-checked="true"><p>done</p></li><ul><li><p>under</p></li></ul></ul></b>',
      ],
      markdown: ['**Bold** and *slanted*\n\n- [x] done\n  - under'],
    },
    {
      from: 'a website',
      html: [
        '<div><p>See <a href="https://example.com/a_(b)">the <b>site</b></a> or ',
        '<a href="https://example.com/">https://example.com</a>, ',
        '<code>a*b</code><br>2 * 3, snake_case, _x_, &lt;b&gt;</p>',
        '<button>Copy</button>',
        '<div class="highlight"><pre><code class="language-ts">if (a) {\n  b\n}</code></pre></div>',
        '<blockquote><p>One</p><p>Two</p></blockquote><hr>',
        '<p><img src="https://example.com/p.png" alt="A picture"></p></div>',
      ],
      markdown: [
        'See [the **site**](<https://example.com/a_(b)>) or https://example.com, ',
        '`a*b`\\\n2 \\* 3, snake_case, \\_x\\_, \\<b>\n\n',
        '```ts\nif (a) {\n  b\n}\n```\n\n',
        '> One\n>\n> Two\n\n---\n\n',
        '![A picture](https://example.com/p.png)',
      ],
    },
  ]
  for (const { from, html, markdown } of cases) {
    await page.keyboard.press('Control+a')
    await page.keyboard.press('Delete')
    await paste(page, { html: html.join('') })
    await saveWithShortcut(page)
    expect(await readNote(page, space, 'a.md'), from).toBe(markdown.join(''))
  }
})

test('pasting fits in with what is there', async ({ page, space }) => {
  await saveNote(page, space, 'a.md', '# ')
  await openEditor(page, space, 'a.md')
  await page.keyboard.press('Control+End')
  await paste(page, { html: '<h1>Name</h1><p>text</p>' })
  await page.keyboard.press('Enter')
  await page.keyboard.type('- ')
  await paste(page, { html: '<ul><li>a</li><li>b</li></ul>' })
  // Markdown and code stay unchanged, regardless of other formats.
  await page.keyboard.press('Enter')
  await page.keyboard.press('Enter')
  await paste(page, { html: '<p>**not** this</p>', plain: '**x** [y](z.md)' })
  await page.keyboard.press('Enter')
  await paste(page, { html: '<pre style="color:red"><b>a</b>_b</pre>', plain: 'a_b*' })
  await page.keyboard.press('Shift+Home')
  await paste(page, { plain: 'https://example.com' })
  await page.keyboard.press('Enter')
  const pngOfOnePixel =
    'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg=='
  await paste(page, {
    html: `<p>in <img src="data:image/png;base64,${pngOfOnePixel}"> text<img src="file:///C:/x.png"></p>`,
  })
  await expect(page.getByText('couldn’t be pasted')).toBeVisible()
  await expect.poll(() => getEditor(page).innerText()).not.toContain('Sending')
  await saveWithShortcut(page)
  const text = await readNote(page, space, 'a.md')
  expect(text.replace(/picture-[\d-]+\.png/, 'picture-<time>.png')).toBe(lines(
    ...['# Name', '', 'text', ''],
    ...['- a', '- b', ''],
    ...['**x** [y](z.md)', ''],
    ...['[a_b*](https://example.com)', ''],
    'in ![](_assets/picture-<time>.png) text',
  ))
})

test('exporting pages as files, and importing them', async ({ page, space }, info) => {
  await saveNote(page, space, 'guides/a.md', '# First\n\n[b](b.md)')
  await saveNote(page, space, 'guides/b.md', '# Second')
  await page.goto(`/s/${space}/guides/a`)
  await expect(page).toHaveURL(new RegExp(`/s/${space}/guides/a$`))
  await page.getByRole('button', { name: 'More', exact: true }).click()
  const [markdown] = await Promise.all([
    page.waitForEvent('download'),
    page.getByRole('menuitem', { name: 'Download as markdown' }).click(),
  ])
  expect(markdown.suggestedFilename()).toBe('a.md')

  await page.locator('.tree .side-row', { hasText: 'guides' }).click({ button: 'right' })
  const [zip] = await Promise.all([
    page.waitForEvent('download'),
    page.getByRole('menuitem', { name: 'Download as .zip' }).click(),
  ])
  expect(zip.suggestedFilename()).toBe('guides.zip')
  const zipPath = info.outputPath('guides.zip')
  await zip.saveAs(zipPath)

  await page.goto(`/s/${space}/`)
  await page.getByRole('button', { name: 'More', exact: true }).click()
  const [fileChooser] = await Promise.all([
    page.waitForEvent('filechooser'),
    page.getByRole('menuitem', { name: 'Import' }).click(),
  ])
  await fileChooser.setFiles(zipPath)
  await expect(page.getByText('Imported 2 pages.')).toBeVisible()
  await expect(page).toHaveURL(new RegExp(`/s/${space}/Imported/guides/$`))
  await page.locator('.entry', { hasText: 'First' }).click()
  await page.locator('.page a', { hasText: 'b' }).click()
  await expect(page).toHaveURL(new RegExp(`/s/${space}/Imported/guides/b$`))
})

test('a folder opens in the same way everywhere, with and without a text', async ({ page, space }) => {
  await saveNote(page, space, 'Start.md', '# Start')
  await saveNote(page, space, 'guides/more/deep.md', '# Deep')
  await page.goto(`/s/${space}/Start`)
  const tree = page.locator('.tree').first()
  const contents = page.locator('.contents')
  const guidesAddress = new RegExp(`/s/${space}/guides/$`)

  // In the sidebar, a click opens a folder on the screen too. Another click only folds it.
  await tree.getByText('guides').click()
  await expect(page).toHaveURL(guidesAddress)
  await expect(page.getByRole('heading', { name: 'guides', level: 1 })).toBeVisible()
  await expect(contents.locator('.entry')).toHaveText(/more/)
  await expect(tree.getByText('more')).toBeVisible()
  await tree.getByText('guides').click()
  await expect(tree.getByText('more')).toBeHidden()
  await expect(page).toHaveURL(guidesAddress)

  await page.locator('.crumbs a').first().click()
  await contents.getByText('guides').click()
  await expect(page).toHaveURL(guidesAddress)
  await contents.getByText('more').click()
  await expect(contents.locator('.entry')).toHaveText(/Deep/)
  await expect(tree.locator('.selected')).toHaveText('more')

  await contents.getByRole('button', { name: 'New folder' }).click()
  await page.getByLabel('Name').fill('Empty')
  await page.getByRole('button', { name: 'Create' }).click()
  await expect(page.getByRole('heading', { name: 'Empty', level: 1 })).toBeVisible()
  await expect(contents).toContainText('No pages yet.')
  await expect(tree.locator('.selected')).toHaveText('Empty')

  await tree.getByText('guides').click()
  await page.keyboard.press('e')
  await expect(getEditor(page)).toBeFocused()
  await page.getByRole('button', { name: 'Done', exact: true }).click()
  await expect(contents.locator('.entry')).toHaveText(/more/)
  expect((await page.request.get(`/api/spaces/${space}/notes/guides/index.md`)).status()).toBe(404)

  await page.getByRole('button', { name: 'Edit', exact: true }).click()
  await page.keyboard.press('Control+End')
  await page.keyboard.type('About these guides.')
  await expect(page.locator('.save-bar')).toBeVisible()
  await tree.getByText('Start').click()
  await expect(page.locator('.page')).toContainText('Start')
  await tree.getByText('guides').click()
  await expect(getEditor(page)).toContainText('About these guides.')
  await page.getByRole('button', { name: 'Save', exact: true }).click()
  await expect(page.locator('.page')).toContainText('About these guides.')
  await expect(contents.locator('.entry')).toHaveText(/more/)
  expect(await readNote(page, space, 'guides/index.md')).toContain('# guides')
})

test('a space is a folder too', async ({ page, space }) => {
  await saveNote(page, space, 'index.md', '# Welcome\n\nHello')
  await saveNote(page, space, 'a.md', '# A')
  await page.goto(`/s/${space}/`)
  await expect(page.locator('.page')).toContainText('Hello')
  await expect(page.locator('.contents .entry')).toHaveText(/A/)
  await expect(page.locator('.tree a')).toHaveText(['A'])
  await expect(page.locator('.space .selected')).toContainText(space)
})

test('the address of a space also works without the slash', async ({ page, space }) => {
  await saveNote(page, space, 'guide.md', '# Guide')
  await page.goto(`/s/${space}`)
  await expect(page.getByRole('main').getByRole('link', { name: /Guide/ }).first()).toBeVisible()
})

test('a page, a folder and a space each have one menu, wherever it opens', async ({ page, space }) => {
  await saveNote(page, space, 'a.md', '# A\n\nText')
  await saveNote(page, space, 'guides/index.md', '# Guides\n\nText')
  const items = page.getByRole('menuitem')
  const topMenu = page.getByRole('button', { name: 'More', exact: true })
  async function getItems(open: () => Promise<void>) {
    await open()
    await expect(items.first()).toBeVisible()
    const labels = await items.allTextContents()
    await page.keyboard.press('Escape')
    await expect(items).toHaveCount(0)
    return labels
  }

  await page.goto(`/s/${space}/`)
  for (const name of ['A', 'Guides']) {
    const inSidebar = await getItems(() => page.locator('.tree a', { hasText: name }).click({ button: 'right' }))
    const inFolder = await getItems(() => page.locator('.entry', { hasText: name }).click({ button: 'right' }))
    await page.locator('.tree a', { hasText: name }).click()
    await expect(page.locator('.page')).toContainText(`${name}Text`)
    const atTop = await getItems(() => topMenu.click())
    expect(inSidebar).toEqual(atTop)
    expect(inFolder).toEqual(atTop)
    expect(atTop).toContain('Export to Word')
    await page.goto(`/s/${space}/`)
  }

  const spaceRow = page.locator('.side .space', { hasText: space })
  const ofOpenSpace = await getItems(() => spaceRow.click({ button: 'right' }))
  expect(await getItems(() => topMenu.click())).toEqual(ofOpenSpace)
  await page.getByRole('link', { name: 'Home', exact: true }).click()
  expect(await getItems(() => spaceRow.click({ button: 'right' }))).toEqual(ofOpenSpace)

  await spaceRow.click({ button: 'right' })
  await chooseInMenu(page, 'New folder')
  await page.getByLabel('Name').fill('Plans')
  await page.getByRole('button', { name: 'Create' }).click()
  await expect(page).toHaveURL(new RegExp(`/s/${space}/Plans/$`))
  await expect(page.locator('.tree .selected')).toHaveText('Plans')
})

test('deleting the open page leads to the space, without blaming someone else', async ({ page, space }) => {
  await saveNote(page, space, 'a.md', '# A')
  await saveNote(page, space, 'b.md', '# B')
  await page.goto(`/s/${space}/a`)
  await page.getByRole('button', { name: 'More', exact: true }).click()
  await chooseInMenu(page, 'Delete')
  await page.getByRole('button', { name: 'Delete', exact: true }).click()
  await expect(page).toHaveURL(new RegExp(`/s/${space}/$`))
  await expect(page.locator('.tree a')).toHaveText(['B'])
  await expect(page.getByText('Someone moved or deleted this page.')).toHaveCount(0)
})

test('a second click closes a menu, and dropdowns work with the keyboard', async ({ page, space }) => {
  await saveNote(page, space, 'a.md', '# A')
  await page.goto(`/s/${space}/a`)
  const menu = page.getByRole('menu')
  for (const name of ['More', 'Your account']) {
    const button = page.getByRole('button', { name, exact: true })
    await button.click()
    await expect(menu).toBeVisible()
    await button.click()
    await expect(menu).toHaveCount(0)
    await button.click()
    await expect(menu).toBeVisible()
    await page.keyboard.press('Escape')
    await expect(menu).toHaveCount(0)
  }

  await page.getByTitle('New space').click()
  const access = page.getByLabel('Access for everyone')
  await access.click()
  await expect(menu).toBeVisible()
  await access.click()
  await expect(menu).toHaveCount(0)
  await access.focus()
  await page.keyboard.press('Enter')
  await expect(page.getByRole('menuitemradio', { name: 'Read and write' })).toBeFocused()
  await page.keyboard.press('n') // selects "No access", without the shortcut for a new page
  await page.keyboard.press('Enter')
  await expect(access).toHaveText('No access')
  await page.keyboard.press('ArrowDown')
  await page.keyboard.press('Enter')
  await page.keyboard.press('Escape') // closes the list, not the dialog
  await expect(page.getByRole('dialog')).toBeVisible()
})

test('the contents list marks where the user is, for reading and in the editor', async ({ page, space }) => {
  const parts = Array.from({ length: 12 }, (_, i) => `## Part ${i + 1}\n\n${'Some words. '.repeat(150)}\n`)
  await saveNote(page, space, 'a.md', `# A\n\nStart\n\n${parts.join('\n')}`)
  await page.goto(`/s/${space}/a`)
  const current = page.locator('.outline [aria-current]')
  const outline = page.locator('.outline')
  await expect(outline).toBeVisible()
  await expect(current).toHaveCount(0) // above the first heading
  for (const part of ['Part 5', 'Part 2']) {
    await outline.locator('a', { hasText: part }).click()
    await expect(current).toContainText(part)
  }
  await page.locator('.page h2', { hasText: 'Part 7' }).evaluate((heading) => scrollTo(0, heading.getBoundingClientRect().top + scrollY + 200))
  await expect(current).toContainText('Part 7')
  await page.keyboard.press('End')
  await expect(current).toContainText('Part 12')

  await page.getByRole('button', { name: 'Edit', exact: true }).click()
  await expect(getEditor(page)).toBeFocused()
  await outline.locator('a', { hasText: 'Part 4' }).click()
  await expect(current).toContainText('Part 4')
  await expect(page.locator('.cm-heading', { hasText: 'Part 4' })).toBeInViewport()
})

test('long names stay readable in the sidebar', async ({ page, space }) => {
  const longTitle = 'How we move a customer to the new data centre'
  await saveNote(page, space, `guides/more/long.md`, `# ${longTitle}`)
  await saveNote(page, space, 'word.md', `# ${'word'.repeat(40)}`)
  await page.goto(`/s/${space}/guides/more/long`)
  const isCut = await page.locator('.tree .selected .grow').evaluate((name) => name.scrollHeight > name.clientHeight + 1)
  expect(isCut).toBe(false)
  const overflow = await page.locator('.side nav').evaluate((nav) => nav.scrollWidth - nav.clientWidth)
  expect(overflow).toBe(0)
})

test('the next line of a callout is in its box before anything is in it', async ({ page, space }) => {
  await saveNote(page, space, 'a.md', '# A\n\n')
  await page.goto(`/s/${space}/a`)
  await page.getByRole('button', { name: 'Edit', exact: true }).click()
  await page.locator('.cm-content').click()
  await page.keyboard.press('Control+End')
  await page.keyboard.type('> [!WARNING]')
  await page.keyboard.press('Enter')
  const callout = page.locator('.cm-callout')
  await expect(callout.locator('.cm-line')).toHaveCount(2)
  await page.keyboard.type('Careful')
  await page.keyboard.press('Enter')
  await expect(callout.locator('.cm-line')).toHaveCount(4) // with the empty line between the paragraphs
  await page.keyboard.press('Enter')
  await expect(callout.locator('.cm-line')).toHaveCount(2)
})

test('dragging pages to another place', async ({ page, space }) => {
  for (const name of ['A', 'B', 'C']) await saveNote(page, space, `${name}.md`, `# ${name}`)
  await saveNote(page, space, 'guides/D.md', '# D\n\n[a](../A.md)')
  await page.goto(`/s/${space}/C`)
  function getRow(title: string) {
    return page.locator('.tree .side-row').filter({ has: page.getByText(title, { exact: true }) })
  }
  function getTitles() {
    return page.locator('.tree .side-row .grow').allTextContents()
  }
  /** Near the upper edge of a row, for a drop before it. */
  const upperEdge = { x: 60, y: 3 }

  await expect(getRow('guides')).toBeVisible()
  await expect.poll(getTitles).toEqual(['A', 'B', 'C', 'guides'])

  await getRow('C').dragTo(getRow('A'), { targetPosition: upperEdge })
  await expect.poll(getTitles).toEqual(['C', 'A', 'B', 'guides'])
  expect(await readNote(page, space, 'C.md')).toBe('---\norder: 10\n---\n\n# C')
  // A folder without its own page gets one, to store its order.
  await getRow('guides').dragTo(getRow('A'), { targetPosition: upperEdge })
  await expect.poll(getTitles).toEqual(['C', 'guides', 'A', 'B'])
  expect(await readNote(page, space, 'guides/index.md')).toBe('---\norder: 20\n---\n\n# guides\n')

  await getRow('A').dragTo(getRow('guides'))
  await expect.poll(getTitles).toEqual(['C', 'guides', 'B'])
  expect(await readNote(page, space, 'guides/D.md')).toBe('# D\n\n[a](A.md)')
  await getRow('C').dragTo(getRow('guides'))
  await expect(page).toHaveURL(new RegExp(`/s/${space}/guides/C$`)) // the moved page stays open
  await expect(page.locator('.tree .inside').getByText('C', { exact: true })).toBeVisible()
  await getRow('C').dragTo(page.locator('.space', { hasText: space }))
  await expect(page).toHaveURL(new RegExp(`/s/${space}/C$`))
})

test('a page lands where it is dropped, also when someone saves another one meanwhile', async ({ page, space }) => {
  for (const name of ['A', 'B', 'C', 'D']) await saveNote(page, space, `${name}.md`, `# ${name}`)
  await page.goto(`/s/${space}/A`)
  const rows = page.locator('.tree .side-row')
  await expect(rows).toHaveCount(4)

  await rows.nth(3).hover()
  await page.mouse.down()
  // The drop position shows only once the mouse moves within a row.
  for (const x of [60, 61, 62]) await rows.nth(1).hover({ position: { x, y: 3 } })
  await expect(rows.nth(1)).toHaveClass(/drop-before/)
  // Another page arrives between the last movement and the drop.
  await page.evaluate(() => {
    addEventListener('dragover', (event) => { event.preventDefault(); event.stopPropagation() }, true)
  })
  await saveNote(page, space, 'E.md', '# E')
  await expect(rows).toHaveCount(5)
  await page.mouse.up()

  await expect.poll(() => rows.locator('.grow').allTextContents()).toEqual(['A', 'D', 'B', 'C', 'E'])
})

test('on a phone, the sidebar stays until a page opens, and nothing is too wide', async ({ page, space, browser }) => {
  const phone = await openPhone(browser)
  const longWord = 'word'.repeat(40)
  const longTitle = 'A headline that is quite long '.repeat(4) + longWord
  await saveNote(page, space, 'guides/a.md', `# ${longTitle}\n\n${longWord}`)
  const sidebar = phone.locator('.side')
  await phone.goto('/')
  await expect(phone.locator('.change-group').first()).toBeVisible()
  // A phone makes the window larger than its screen when the page is too wide.
  expect(await phone.evaluate(() => innerWidth - visualViewport!.width)).toBeLessThanOrEqual(0)
  await phone.getByTitle('Show or hide the sidebar').tap()
  await sidebar.getByText(`Space ${space}`).tap()
  await sidebar.getByText('guides').tap()
  await sidebar.getByText('A headline').tap()
  await expect(sidebar).toBeHidden()

  await phone.getByRole('button', { name: 'Edit', exact: true }).tap()
  for (const line of [0, 2]) {
    await phone.locator('.cm-line').nth(line).tap()
    expect(await phone.evaluate(() => document.documentElement.scrollWidth - innerWidth)).toBeLessThanOrEqual(0)
  }
  // Taps during the animation of the sidebar all count.
  const sidebarButton = phone.getByTitle('Show or hide the sidebar')
  for (let i = 0; i < 3; i++) await sidebarButton.dispatchEvent('click')
  await expect(sidebar).toBeVisible()
  await sidebarButton.dispatchEvent('click')
  await expect(sidebar).toBeHidden()

  await phone.getByTitle('Show or hide the sidebar').tap()
  await sidebar.getByText('A headline').tap()
  await expect(sidebar).toBeHidden()
})

test('on a phone, a swipe opens and closes the sidebar', async ({ page, space, browser }) => {
  const table = `| ${'A wide column | '.repeat(12)}\n| ${'--- | '.repeat(12)}\n| ${'text | '.repeat(12)}`
  await saveNote(page, space, 'a.md', `# A\n\n${table}\n\n${'Text.\n\n'.repeat(60)}`)
  const phone = await openPhone(browser)
  await phone.goto(`/s/${space}/a`)
  const touches = await phone.context().newCDPSession(phone)
  const wideTable = phone.locator('.page table')
  await expect(wideTable).toBeVisible()
  const sidebar = phone.locator('.side')
  const position = () => sidebar.evaluate((element) => Math.round(element.getBoundingClientRect().right))

  async function moveFinger(from: [number, number], to: [number, number], pauseMs = 0) {
    await touches.send('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: [{ x: from[0], y: from[1] }] })
    for (let step = 1; step <= 10; step++) {
      const x = from[0] + ((to[0] - from[0]) * step) / 10
      const y = from[1] + ((to[1] - from[1]) * step) / 10
      await touches.send('Input.dispatchTouchEvent', { type: 'touchMove', touchPoints: [{ x, y }] })
      if (pauseMs) await phone.waitForTimeout(pauseMs)
    }
  }
  async function swipe(from: [number, number], to: [number, number], pauseMs = 0) {
    await moveFinger(from, to, pauseMs)
    await touches.send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] })
  }

  // The sidebar follows the finger.
  await moveFinger([80, 500], [200, 510])
  await expect(sidebar).toBeVisible()
  expect(await position()).toBeGreaterThan(80)
  expect(await position()).toBeLessThan(130)
  await touches.send('Input.dispatchTouchEvent', { type: 'touchMove', touchPoints: [{ x: 360, y: 510 }] })
  await touches.send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] })
  await expect.poll(position).toBeGreaterThan(330)
  await swipe([300, 500], [100, 500])
  await expect(sidebar).toHaveCount(0)

  // A short and slow one springs back.
  await swipe([80, 500], [180, 500], 40)
  await expect(sidebar).toHaveCount(0)

  // Scrolling, a swipe from the edge, and a table that is scrolled to the right are something else.
  await swipe([80, 600], [130, 300])
  await swipe([5, 500], [300, 500])
  await phone.evaluate(() => scrollTo(0, 0))
  const box = (await wideTable.boundingBox())!
  await wideTable.evaluate((element) => {
    for (let parent: Element | null = element; parent; parent = parent.parentElement) parent.scrollLeft = 200
  })
  await swipe([80, box.y + 20], [300, box.y + 20])
  await expect(sidebar).toHaveCount(0)

  await phone.getByRole('button', { name: 'Edit', exact: true }).tap()
  await expect(getEditor(phone)).toBeFocused()
  await swipe([80, 400], [300, 400])
  await expect(sidebar).toHaveCount(0)
})

test('a page opens at its top, at the heading in its address, or where the user left it', async ({ page, space }) => {
  const longText = Array.from({ length: 80 }, (_, i) => `Line ${i}.`).join('\n\n')
  await saveNote(page, space, 'a.md', `# A\n\n[to the end](#the-end)\n\n${longText}\n\n## The end\n\n[on to b](b.md)`)
  await saveNote(page, space, 'b.md', `# B\n\n${longText}\n\n## Far down\n\n${longText}\n\n[to a](a.md)`)
  function getScrollTop() {
    return page.evaluate(() => Math.round(scrollY))
  }
  function getTitle(title: string) {
    return page.locator('.page h1', { hasText: title })
  }
  async function getDistanceTo(scrollTop: number) {
    return Math.abs((await getScrollTop()) - scrollTop)
  }

  await page.goto(`/s/${space}/a`)
  await page.getByRole('link', { name: 'on to b' }).scrollIntoViewIfNeeded()
  const scrollTopBefore = await getScrollTop()
  expect(scrollTopBefore).toBeGreaterThan(500)
  await page.getByRole('link', { name: 'on to b' }).click()
  await expect(getTitle('B')).toBeInViewport()
  expect(await getScrollTop()).toBe(0)

  await page.goBack()
  await expect(getTitle('A')).toBeAttached()
  await expect.poll(() => getDistanceTo(scrollTopBefore)).toBeLessThan(3)
  await page.reload()
  await expect(getTitle('A')).toBeAttached()
  await expect.poll(() => getDistanceTo(scrollTopBefore)).toBeLessThan(3)

  await saveNote(page, space, 'c.md', '# C')
  await expect(page.locator('.tree a', { hasText: 'C' })).toBeVisible()
  expect(await getDistanceTo(scrollTopBefore)).toBeLessThan(3)

  await page.locator('.side .home').click()
  await expect(page.locator('main .home')).toBeVisible()
  expect(await getScrollTop()).toBe(0)

  await page.goto(`/s/${space}/a`)
  await page.getByRole('link', { name: 'to the end' }).click()
  await expect(page.getByRole('heading', { name: 'The end' })).toBeInViewport()
  await page.goBack()
  await expect.poll(getScrollTop).toBe(0)
  await page.goForward()
  await expect(page.getByRole('heading', { name: 'The end' })).toBeInViewport()

  await page.goto(`/s/${space}/b#far-down`)
  await expect(page.getByRole('heading', { name: 'Far down' })).toBeInViewport()
  expect(await getScrollTop()).toBeGreaterThan(500)
})

test('back shows the page at once, but never an old one', async ({ page, space, browser }) => {
  await saveNote(page, space, 'a.md', '# A\n\nfirst words')
  await saveNote(page, space, 'b.md', '# B')
  const phone = await openPhone(browser)
  await phone.goto(`/s/${space}/a`)
  await expect(phone.locator('.page')).toContainText('first words')

  // Phones take a screenshot when the address changes, and show it during a swipe back.
  // This records whether the sidebar is visible at that moment.
  await phone.evaluate(() => {
    const originalPushState = history.pushState
    history.pushState = function (...args) {
      document.body.dataset.sidebarCount = String(document.querySelectorAll('.sidebar, .shade').length)
      originalPushState.apply(this, args)
    }
  })
  await phone.getByTitle('Show or hide the sidebar').tap()
  await phone.locator('.tree a', { hasText: 'B' }).tap()
  await expect(phone.locator('.page h1')).toHaveText('B')
  await expect(phone.locator('body')).toHaveAttribute('data-sidebar-count', '0')

  // The page shows before the next frame, without a request or an animation.
  await phone.route('**/api/spaces/*/notes/a.md', (route) => route.abort())
  const nextFrame = await phone.evaluate(async () => {
    const isBack = new Promise((resolve) => addEventListener('popstate', resolve, { once: true }))
    history.back()
    await isBack
    await new Promise(requestAnimationFrame)
    return {
      title: document.querySelector('.page h1')!.textContent,
      opacity: getComputedStyle(document.querySelector('.note')!).opacity,
    }
  })
  expect(nextFrame).toEqual({ title: 'A', opacity: '1' })
  await phone.unroute('**/api/spaces/*/notes/a.md')

  await phone.goForward()
  await expect(phone.locator('.page h1')).toHaveText('B')
  await saveNote(page, space, 'a.md', '# A new\n\nother words', 1)
  await phone.getByTitle('Show or hide the sidebar').tap()
  await expect(phone.locator('.tree a', { hasText: 'A new' })).toBeVisible()
  await phone.goBack()
  await expect(phone.locator('.page')).toContainText('other words')
})

test('on a phone, everything in the settings has room', async ({ page, space, browser }) => {
  const site = { slug: space, folder: '', target: '', isPublic: false, settings: { title: 'The handbook of our company' } }
  expect((await page.request.post(`/api/spaces/${space}/sites`, { data: site })).ok()).toBe(true)

  const phone = await openPhone(browser)
  /** The texts and buttons that overflow their container. */
  async function getCrampedParts() {
    return phone.locator('.sheet').evaluateAll((sheets) => sheets.flatMap((sheet) => {
      const sheetEdge = sheet.getBoundingClientRect().right
      const parts = [...sheet.querySelectorAll<HTMLElement>('*')].filter((part) => part.checkVisibility())
      const crampedParts = parts.filter((part) => {
        const isTooNarrow = part.clientWidth > 0 && part.scrollWidth > part.clientWidth + 1
        const isCutOnPurpose = part.matches('.truncate, input, select')
        return (isTooNarrow && !isCutOnPurpose) || part.getBoundingClientRect().right > sheetEdge
      })
      return crampedParts.map((part) => part.textContent.trim())
    }))
  }

  const accountSections = ['account', 'tokens'].map((id) => `/account#${id}`)
  const organisationSections = ['general', 'teams', 'administrators'].map((id) => `/organisation#${id}`)
  const teamSections = ['people', 'templates', 'general'].map((id) => `/teams/team#${id}`)
  const spaceSections = ['general', 'people', 'sites'].map((id) => `/s/${space}/-/settings#${id}`)
  for (const address of [...accountSections, ...organisationSections, ...teamSections, ...spaceSections]) {
    await phone.goto(address)
    await expect(phone.locator('.sheet').first()).toBeVisible()
    if (address.endsWith('sites')) await expect(phone.getByText('The handbook of our company')).toBeVisible()
    expect(await getCrampedParts(), address).toEqual([])
    expect(await phone.evaluate(() => document.documentElement.scrollWidth - innerWidth)).toBeLessThanOrEqual(0)
  }

  await phone.getByRole('button', { name: 'Edit', exact: true }).tap()
  await phone.getByLabel('Show a landing page').check()
  await phone.getByRole('button', { name: 'Link', exact: true }).last().tap()
  await phone.getByRole('button', { name: 'Link', exact: true }).nth(1).tap()
  expect(await getCrampedParts()).toEqual([])
  expect((await phone.getByLabel('Link address').first().boundingBox())!.width).toBeGreaterThan(200)
})

test('a page breaks its lines at the same places while it is edited', async ({ page, space }) => {
  const words = 'some words that go on for a while '.repeat(3).trim()
  const text = lines(
    '# A', '', words, words, words, '', `- ${words}`, `  ${words}`, '',
    '| Kind | Fence | For |', '| - | - | - |', `| \`sequence\` | \`diagram sequence\` | ${words} ${words} |`,
  )
  await saveNote(page, space, 'a.md', text)

  await page.goto(`/s/${space}/a`)
  const readHeights = {
    paragraph: (await page.locator('.page p').first().boundingBox())!.height,
    table: (await page.locator('.page table').boundingBox())!.height,
  }
  await page.getByRole('button', { name: 'Edit', exact: true }).click()
  const paragraph = getEditor(page).locator('.cm-line', { hasText: 'some words' }).first()
  await expect.poll(async () => Math.abs((await paragraph.boundingBox())!.height - readHeights.paragraph)).toBeLessThan(2)
  await expect.poll(async () => Math.abs((await page.locator('.cm-rendered table').boundingBox())!.height - readHeights.table)).toBeLessThan(2)

  await paragraph.click()
  await expect(getEditor(page).locator('.cm-line', { hasText: 'some words' })).toHaveCount(2)
  expect(Math.abs((await paragraph.boundingBox())!.height - readHeights.paragraph)).toBeLessThan(2)
})

test('in: limits the search to a space or folder', async ({ page, space }) => {
  const plugins = `${space}-plugins`
  const spaceName = `Plugins ${space}`
  await page.request.post('/api/spaces', { data: { slug: plugins, name: spaceName, team: 'team' } })
  await saveNote(page, plugins, 'Crafting/recipes.md', '# Numbat recipes')
  await saveNote(page, plugins, 'Mining/ores.md', '# Numbat ores')
  await saveNote(page, space, 'a.md', '# Numbat elsewhere')
  await page.goto(`/s/${space}/a`)
  await expect(page.locator('.page')).toBeVisible()

  const search = page.locator('.search')
  const input = page.getByRole('searchbox')
  await page.keyboard.press('Control+k')
  await input.fill('numbat')
  await expect(search.locator('strong')).toHaveCount(3)

  // Tab goes on to the folders of the space.
  await input.fill(`numbat in:plugins ${space}`)
  await expect(search.locator('.place-name')).toHaveText([spaceName])
  await input.press('Tab')
  await expect(input).toHaveValue(`numbat in:${spaceName}/`)
  await expect(search.locator('.place-name')).toHaveText([`${spaceName} › Crafting`, `${spaceName} › Mining`])
  await input.pressSequentially('craft')
  await input.press('Enter')
  await expect(input).toHaveValue('numbat')
  await expect(search.locator('strong')).toHaveText(['Numbat recipes'])

  await search.getByRole('button', { name: `Remove ${spaceName} › Crafting` }).click()
  await expect(search.locator('strong')).toHaveCount(3)

  await input.fill('in:nowhere')
  await expect(search).toContainText('No spaces match “nowhere”.')
  await input.fill(`in:${spaceName}`)
  await input.press('Enter')
  await input.fill('numbat')
  await expect(search.locator('strong')).toHaveCount(2)
  await input.fill('')
  await input.press('Backspace')
  await expect(search.locator('.chosen-place')).toHaveCount(0)
})

test('the sidebar and the search show one team at a time', async ({ page, space }) => {
  const team = `${space}-team`
  const otherSpace = `${space}-other`
  await page.request.post('/api/teams', { data: { name: `Team ${space}`, slug: team } })
  await page.request.post('/api/spaces', { data: { slug: otherSpace, name: `Other ${space}`, team } })
  await saveNote(page, space, 'a.md', '# Platypus one\n')
  await saveNote(page, otherSpace, 'a.md', '# Platypus two\n')

  await page.goto(`/s/${space}/a`)
  const sidebar = page.locator('.side')
  await expect(sidebar.getByRole('link', { name: `Space ${space}`, exact: true })).toBeVisible()
  await expect(sidebar.getByText(`Other ${space}`)).toHaveCount(0)

  await sidebar.getByTitle('Team menu').click()
  await page.getByRole('menuitemradio', { name: `Team ${space}` }).click()
  await expect(sidebar.getByText(`Other ${space}`)).toBeVisible()
  await expect(sidebar.getByText(`Space ${space}`)).toHaveCount(0)
  await page.keyboard.press('Control+k')
  await page.getByRole('searchbox').fill('platypus')
  await expect(page.locator('.search').getByText('Platypus two').first()).toBeVisible()
  await expect(page.locator('.search').getByText('Platypus one')).toHaveCount(0)

  await page.goto(`/s/${space}/a`)
  await expect(sidebar.getByRole('link', { name: `Space ${space}`, exact: true })).toBeVisible()
})

test('personal spaces are only for one person, until they move to a team', async ({ page, space }) => {
  await page.goto('/')
  const sidebar = page.locator('.side')
  await sidebar.getByTitle('Team menu').click()
  await page.getByRole('menuitemradio', { name: 'Personal', exact: true }).click()
  await expect(sidebar.getByRole('link', { name: 'Notes', exact: true })).toBeVisible()
  await expect(sidebar.getByText(`Space ${space}`)).toHaveCount(0)

  const name = `Plan ${space}`
  await sidebar.getByTitle('New space').click()
  await expect(page.getByLabel(/^Access for everyone/)).toHaveCount(0)
  await page.getByLabel('Name').fill(name)
  await page.getByRole('button', { name: 'Create' }).click()
  await sidebar.getByRole('link', { name, exact: true }).click({ button: 'right' })
  await page.getByRole('menuitem', { name: 'Space settings' }).click()
  await expect(page.getByRole('link', { name: 'General' })).toBeVisible()
  for (const section of ['People', 'Git', 'Sites']) await expect(page.getByRole('link', { name: section, exact: true })).toHaveCount(0)

  await expect(page.getByLabel('Team access')).toHaveCount(0)
  await page.getByText('Personal', { exact: true }).click()
  await page.getByRole('menuitemradio', { name: 'Team', exact: true }).click()
  await expect(page.getByLabel('Team access')).toBeVisible()
  await page.getByRole('button', { name: 'Save' }).click()
  await expect(page.getByRole('link', { name: 'People', exact: true })).toBeVisible()
})

test('an invite from a space is for a member of the team, or for a guest', async ({ browser, page, space }) => {
  const otherSpace = `${space}-other`
  await page.request.post('/api/spaces', { data: { slug: otherSpace, name: `Other ${space}`, team: 'team' } })

  async function invite(role: string | null) {
    await page.goto(`/s/${space}/-/settings#people`)
    await page.getByRole('button', { name: 'Invite by link' }).click()
    if (role) {
      await page.locator('dialog .select').click()
      await page.getByRole('menuitemradio', { name: role, exact: true }).click()
    }
    const answer = page.waitForResponse((response) => response.url().endsWith('/invites'))
    await page.getByRole('button', { name: 'Copy link' }).click()
    return ((await (await answer).json()) as { invite: string }).invite
  }
  /** Returns whether the new account can open each of the two spaces. */
  async function register(name: string, invite: string) {
    const context = await browser.newContext()
    const account = { name, email: `${name}-${space}@example.com`, password: 'long enough for a test', invite }
    expect((await context.request.post('/api/accounts', { data: account })).ok()).toBe(true)
    await context.request.post('/api/session', { data: account })
    const access = []
    for (const slug of [space, otherSpace]) access.push((await context.request.get(`/api/spaces/${slug}`)).ok())
    await context.close()
    return access
  }

  expect(await register('member', await invite(null))).toEqual([true, true])
  expect(await register('guest', await invite('Guest: read'))).toEqual([true, false])
})

test('someone invited to a team sees its spaces, and a guest only theirs', async ({ browser, page, space }) => {
  await page.goto('/')
  await page.getByTitle('Team menu').click()
  await page.getByRole('menuitem', { name: 'New team' }).click()
  await page.getByLabel('Name').fill(`Team ${space}`)
  await page.getByRole('button', { name: 'Create' }).click()
  await expect(page).toHaveURL(`/teams/team-${space}`)
  await expect(page.getByText('1 person')).toBeVisible()

  // Not every browser can read the clipboard, so the test takes the invite from the request.
  const answer = page.waitForResponse((response) => response.url().endsWith('/invites'))
  await page.getByRole('button', { name: 'Invite by link' }).click()
  await page.getByRole('button', { name: 'Copy link' }).click()
  const { invite } = (await (await answer).json()) as { invite: string }

  const context = await browser.newContext()
  const newUser = await context.newPage()
  await newUser.goto(`/sign-in?invite=${invite}`)
  await newUser.getByLabel('Your name').fill('Nora New')
  await newUser.getByLabel(/email/i).fill(`${space}@example.com`)
  await newUser.getByLabel(/password/i).fill('long enough for a test')
  await newUser.locator('form button').last().click()

  await expect(newUser.getByRole('heading', { name: /Nora/ })).toBeVisible()
  await newUser.getByTitle('Team menu').click()
  await expect(newUser.getByRole('menuitem')).toHaveText(['Team settings'])
  await newUser.keyboard.press('Escape')
  await newUser.goto('/organisation')
  await expect(newUser).toHaveURL('/')
  await newUser.locator('.side').getByTitle('New space').click()
  await newUser.getByLabel('Name').fill(`Ours ${space}`)
  await newUser.getByRole('button', { name: 'Create' }).click()
  await expect(newUser.locator('.side').getByText(`Ours ${space}`)).toBeVisible()

  // A guest in a space of the first team, which has no button for a new space.
  await page.request.post(`/api/spaces/${space}/members`, { data: { email: `${space}@example.com`, role: 'reader' } })
  await newUser.goto(`/s/${space}/`)
  await newUser.getByTitle('Team menu').click()
  await expect(newUser.getByRole('menuitemradio')).toHaveCount(3) // Personal and two teams
  await expect(newUser.getByRole('menuitem')).toHaveCount(0)
  await newUser.keyboard.press('Escape')
  await expect(newUser.locator('.side').getByText(`Space ${space}`)).toBeVisible()
  await expect(newUser.locator('.side').getByTitle('New space')).toHaveCount(0)
  await context.close()
})
