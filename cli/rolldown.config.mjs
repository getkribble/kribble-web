import { defineConfig } from 'rolldown'
import { thirdPartyLicensesPlugin } from './third-party-licenses.mjs'

const output = { minify: true }

export default defineConfig([
  {
    input: { engine: 'src/main.ts', 'vscode-preview': 'src/vscode-preview/render.ts' },
    platform: 'node',
    // sharp has platform-specific binaries, so it stays in node_modules.
    external: ['sharp'],
    plugins: [thirdPartyLicensesPlugin],
    // npm starts the file directly on Linux and macOS, which takes the first line.
    output: {
      ...output,
      dir: 'dist/bin',
      entryFileNames: '[name].mjs',
      chunkFileNames: '[name].mjs',
      // Without the second group, each of Shiki's languages would be a file.
      codeSplitting: { groups: [{ name: 'shared', minShareCount: 2 }, { name: 'languages', test: /@shikijs/ }] },
      banner: ({ name }) => (name === 'engine' ? '#!/usr/bin/env node' : ''),
    },
  },
  {
    input: 'src/live-page-in-browser.ts',
    platform: 'browser',
    output: { ...output, file: 'dist/live-page/live-page.js', codeSplitting: false },
  },
  {
    input: 'src/vscode-preview/in-browser.ts',
    platform: 'browser',
    output: { ...output, file: 'dist/vscode-preview/preview.js', codeSplitting: false, format: 'iife' },
  },
])
