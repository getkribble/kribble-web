import { readFileSync, realpathSync } from 'node:fs'
import vue from '@vitejs/plugin-vue'
import type { Plugin } from 'vite'
import { defineConfig } from 'vitest/config'

// product.json is the only source of the product name.
const product = JSON.parse(readFileSync('../product.json', 'utf8')) as { name: string }

/** Makes the web app installable, with its own window and icon. */
const manifest = {
  id: '/',
  name: product.name,
  start_url: '/',
  scope: '/',
  display: 'standalone',
  background_color: '#ffffff',
  theme_color: '#ffffff',
  icons: [
    { src: '/icons/192.png', sizes: '192x192', type: 'image/png' },
    { src: '/icons/512.png', sizes: '512x512', type: 'image/png' },
    // Phones crop this one to the shape of their icons.
    { src: '/icons/filled.png', sizes: '512x512', type: 'image/png', purpose: 'maskable' },
  ],
}

const manifestPlugin: Plugin = {
  name: 'manifest',
  apply: 'build',
  transformIndexHtml: () => [{ tag: 'link', attrs: { rel: 'manifest', href: '/app.webmanifest' } }],
  generateBundle() {
    this.emitFile({ type: 'asset', fileName: 'app.webmanifest', source: JSON.stringify(manifest, null, 2) })
  },
}

const productNamePlugin: Plugin = {
  name: 'product-name',
  transformIndexHtml: (html) => html.replace('%PRODUCT%', product.name),
}

/** During development, the server of demo.mjs answers what Vite doesn't. */
const serverAddress = 'http://localhost:5080'

/** These can be links to other folders, which Vite serves only when they are allowed. */
const packages = ['engine', 'blocks'].map((name) => realpathSync(`node_modules/@kribble/${name}`))

export default defineConfig({
  plugins: [vue(), productNamePlugin, manifestPlugin],
  server: {
    port: 5173,
    proxy: { '/api': serverAddress, '/sites': serverAddress },
    fs: { allow: ['..', ...packages] },
  },
  build: { license: { fileName: 'third-party-licenses.md' } },
  test: { include: ['src/**/*.test.ts'] },
})
