// The server sends the .br files instead of the originals.
import { readFileSync, readdirSync, writeFileSync } from 'node:fs'
import { brotliCompressSync, constants } from 'node:zlib'

const BROTLI_QUALITY = 9 // the maximum is 11, which is much slower for a few percent
const FOLDER = 'dist/assets'

for (const name of readdirSync(FOLDER)) {
  if (!/\.(js|css)$/.test(name)) continue
  const compressed = brotliCompressSync(readFileSync(`${FOLDER}/${name}`), {
    params: { [constants.BROTLI_PARAM_QUALITY]: BROTLI_QUALITY },
  })
  writeFileSync(`${FOLDER}/${name}.br`, compressed)
}
