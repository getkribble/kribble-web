import type { AddedBlock } from './api'
import { addBlocks, type BlockDefinition } from './engine'
import { addBlockBehaviour, type BlockBehaviour } from './page-ui'

export async function loadAddedBlocks(blocks: AddedBlock[]) {
  await Promise.all(blocks.map(loadBlock))
}

/** Without a block that doesn't work, pages show its content. */
async function loadBlock({ definition, styles, behaviour }: AddedBlock) {
  try {
    const [block, blockBehaviour] = await Promise.all([
      importDefault<BlockDefinition>(definition),
      behaviour ? importDefault<BlockBehaviour>(behaviour) : undefined,
      styles ? loadStyles(styles) : undefined,
    ])
    addBlocks([block])
    if (blockBehaviour) addBlockBehaviour(blockBehaviour)
  } catch (error) {
    console.error(`The block at ${definition} can't be used:`, error)
  }
}

async function importDefault<Value>(address: string) {
  const module = (await import(/* @vite-ignore */ address)) as { default: Value }
  return module.default
}

function loadStyles(address: string) {
  const link = document.createElement('link')
  link.rel = 'stylesheet'
  link.href = address
  document.head.append(link)
  return new Promise((resolve, reject) => {
    link.addEventListener('load', resolve)
    link.addEventListener('error', () => reject(new Error(`There are no styles at ${address}.`)))
  })
}
