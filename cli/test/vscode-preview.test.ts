import { expect, test } from 'vitest'
import { loadColours, renderPreview } from '../src/vscode-preview/render'

function render(text: string) {
  return renderPreview(text, { path: 'guide/a.md', filePrefix: 'https://files/', linkPrefix: '/', isDark: false })
}

test('lines count from 0 and have the class that VS Code looks for', () => {
  expect(render('# A\n\nText')).toContain('<h1 id="a" class="code-line" data-line="0">')
  expect(render('Text\n\n> [!TIP]\n> B')).toContain('<div class="code-line callout tip" data-line="2">')
})

test('text that looks like a line mark stays', () => {
  expect(render('`<p data-line="5">`')).toContain('&lt;p data-line=')
})

test('pictures come from the webview, and links lead to the files', () => {
  const html = render('![B](../_assets/b.png) [C](../c.pdf) [D](d.md)')
  expect(html).toContain('src="https://files/_assets/b.png"')
  expect(html).toContain('href="/c.pdf"')
  expect(html).toContain('href="d.md"')
})

test('code has colours once they are loaded', async () => {
  const text = '```js\nconst a = 1\n```'
  await loadColours(text)
  expect(render(text)).toContain('<span class="code-keyword">const</span>')
})
