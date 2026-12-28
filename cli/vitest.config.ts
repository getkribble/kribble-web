import { defineConfig } from 'vitest/config'

export default defineConfig({
  // Ignores added blocks that are installed on this computer.
  test: { env: { KRIBBLE_BLOCKS: '' } },
})
