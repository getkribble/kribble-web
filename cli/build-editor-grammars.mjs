import { mkdirSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'
import { BLOCKS } from '@kribble/blocks'
import { addBlocks, getEditorGrammars } from '@kribble/engine'

const target = join(import.meta.dirname, 'dist/editor-grammars')
mkdirSync(target, { recursive: true })
addBlocks(BLOCKS)
for (const grammar of getEditorGrammars()) {
  writeFileSync(join(target, `${grammar.scopeName}.json`), JSON.stringify(grammar, null, 2))
}
