import { type ChildProcess, spawn } from 'node:child_process'
import { mkdtempSync, rmSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join, resolve } from 'node:path'
import { pathToFileURL } from 'node:url'
import { expect, type Page, test } from '@playwright/test'
import { lines } from './helpers'

const PICTURE = '<svg xmlns="http://www.w3.org/2000/svg" width="80" height="40"><rect width="80" height="40"/></svg>'
const LONG_TEXT = Array.from({ length: 60 }, (_, index) => `Paragraph ${index + 1}.\n`).join('\n')
const PAGE = lines(
  '# News', '', '![logo](logo.svg)', '',
  ':::tabs', '### Windows', 'The installer.', '', '### Linux', 'The package.', ':::', '',
  ':::timeline', '### March', 'The first customers.', ':::', '',
  '```diagram', 'A -> B', '```', '',
  'See [the guide](guide.md#second) and [a site](https://example.com/).', '',
  LONG_TEXT,
)

interface Message {
  id?: number | string
  method?: string
  params?: { uri: string; external?: boolean; selection?: { start: { line: number } } }
  result?: { address: string }
}

class Editor {
  readonly folder = mkdtempSync(join(tmpdir(), 'live-page-'))
  readonly uri = this.getUri('news.md')
  readonly shownDocuments: Message['params'][] = []
  private readonly engine: ChildProcess
  private received = Buffer.alloc(0)
  private onAddress = (_address: string) => {}

  constructor() {
    writeFileSync(join(this.folder, 'logo.svg'), PICTURE)
    writeFileSync(join(this.folder, 'guide.md'), '# Guide\n\n## Second\n')
    const blocks = resolve('../server/Server.Tests/ExampleBlocks')
    this.engine = spawn(process.execPath, [resolve('../dist/engine/bin/engine.mjs'), 'lsp'], {
      env: { ...process.env, KRIBBLE_BLOCKS: blocks },
      stdio: ['pipe', 'pipe', 'inherit'],
    })
    this.engine.stdout!.on('data', (data: Buffer) => this.receive(data))
  }

  async openLivePage(page: Page, text: string) {
    const address = new Promise<string>((resolve) => (this.onAddress = resolve))
    this.send({ id: 1, method: 'initialize', params: { rootUri: pathToFileURL(this.folder).href } })
    this.send({ method: 'textDocument/didOpen', params: { textDocument: { uri: this.uri, text } } })
    this.send({ id: 2, method: 'page/startLivePage', params: {} })
    await page.goto(await address)
    this.goTo({ topLine: 0, cursorLine: 0 })
  }

  goTo(place: { topLine: number; cursorLine: number }) {
    this.send({ method: 'page/showInLivePage', params: { textDocument: { uri: this.uri }, ...place } })
  }

  changeText(text: string) {
    const params = { textDocument: { uri: this.uri }, contentChanges: [{ text }] }
    this.send({ method: 'textDocument/didChange', params })
  }

  getUri(file: string) {
    return pathToFileURL(join(this.folder, file)).href
  }

  async close() {
    const end = new Promise((resolve) => this.engine.once('exit', resolve))
    this.engine.stdin!.end()
    await end
    rmSync(this.folder, { recursive: true })
  }

  private send(message: object) {
    const body = JSON.stringify({ jsonrpc: '2.0', ...message })
    this.engine.stdin!.write(`Content-Length: ${Buffer.byteLength(body)}\r\n\r\n${body}`)
  }

  private receive(data: Buffer) {
    this.received = Buffer.concat([this.received, data])
    while (true) {
      const header = /^Content-Length: (\d+)\r\n\r\n/.exec(this.received.toString('latin1'))
      const end = header ? header[0].length + Number(header[1]) : Infinity
      if (this.received.length < end) return
      const message = JSON.parse(this.received.subarray(header![0].length, end).toString()) as Message
      this.received = this.received.subarray(end)
      if (message.result?.address) this.onAddress(message.result.address)
      if (message.method === 'window/showDocument') this.shownDocuments.push(message.params)
    }
  }
}

let editor: Editor
test.beforeEach(() => void (editor = new Editor()))
test.afterEach(() => editor.close())

function getLineOf(text: string) {
  return PAGE.split('\n').findIndex((line) => line.includes(text))
}

test('blocks work in the live page, also those that someone added', async ({ page }) => {
  await editor.openLivePage(page, PAGE)
  await expect(page.locator('.page h1')).toHaveCSS('font-family', /Fraunces/)
  await expect.poll(() => page.locator('.page img').evaluate((image: HTMLImageElement) => image.naturalWidth)).toBe(80)

  await expect(page.getByRole('tab', { name: 'Linux' })).toHaveCSS('border-top-right-radius', '7px')
  await page.getByRole('tab', { name: 'Linux' }).click()
  await expect(page.getByText('The package.')).toBeVisible()
  await expect(page.getByText('The installer.')).toBeHidden()

  await expect(page.locator('ul.timeline')).toHaveCSS('border-left-width', '2px')
  await page.getByRole('button', { name: 'March' }).click()
  await expect(page.getByText('The first customers.')).toBeHidden()

  await page.getByTitle('Full screen').click()
  await expect(page.locator('dialog figure.diagram')).toBeVisible()
})

test('it follows the text and the cursor, and keeps what did not change', async ({ page }) => {
  await editor.openLivePage(page, PAGE)
  await page.getByRole('button', { name: 'March' }).click()
  await page.locator('.page img').evaluate((image) => (image.id = 'the same'))

  const changedPage = PAGE.replace('Paragraph 60.', 'The end.')
  editor.changeText(changedPage)
  await expect(page.getByText('The end.')).toBeAttached()
  // Below a new line, only the line numbers change.
  editor.changeText(changedPage.replace(':::tabs', 'Hello\n\n:::tabs'))
  await expect(page.getByText('Hello')).toBeVisible()
  await expect(page.getByText('The first customers.')).toBeHidden()
  await expect(page.locator('.page img')).toHaveId('the same')
  await page.getByText('Paragraph 3.', { exact: true }).dblclick()
  await expect.poll(() => editor.shownDocuments.at(-1)?.selection?.start.line).toBe(getLineOf('Paragraph 3.') + 2)

  editor.changeText(PAGE)
  await expect(page.getByText('Hello')).toBeHidden()
  editor.goTo({ topLine: 0, cursorLine: getLineOf('The package.') })
  await expect(page.getByText('The package.')).toBeVisible()
  await expect(page.getByText('The installer.')).toBeHidden()

  editor.goTo({ topLine: getLineOf('Paragraph 30.'), cursorLine: getLineOf('The package.') })
  const getTop = () => page.getByText('Paragraph 30.').evaluate((element) => element.getBoundingClientRect().top)
  await expect.poll(getTop).toBeCloseTo(0, 0)
  editor.goTo({ topLine: 0, cursorLine: 0 })
  await expect.poll(() => page.evaluate(() => scrollY)).toBe(0)
})

test('its links open in the editor and in the browser', async ({ page }) => {
  await editor.openLivePage(page, PAGE)
  const address = page.url()
  await page.getByText('the guide').click()
  await expect.poll(() => editor.shownDocuments.at(-1)).toMatchObject({
    uri: editor.getUri('guide.md'),
    selection: { start: { line: 2 } },
  })
  await page.getByText('a site').click()
  await expect.poll(() => editor.shownDocuments.at(-1)).toMatchObject({ uri: 'https://example.com/', external: true })
  expect(page.url()).toBe(address)
  expect(page.context().pages()).toHaveLength(1)
})
