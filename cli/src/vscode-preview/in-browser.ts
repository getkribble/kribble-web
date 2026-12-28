import { BEHAVIOURS } from '@kribble/blocks/page-ui'
import {
  addBlockBehaviour,
  addFullScreenButtons,
  type BlockBehaviour,
  findClickedPicture,
  handleBlockClick,
  handleCopyClick,
  isFullScreenButton,
  openFullScreen,
  revealElement,
  showBlocks,
} from '@kribble/engine/page-ui'

addBlockBehaviour(...BEHAVIOURS)
document.addEventListener('click', handleClick)
window.addEventListener('vscode.markdown.updateContent', showPage)
// VS Code's own script adds the page, sometimes after this one has run, and always before the window has loaded.
if (document.readyState === 'complete') start()
else window.addEventListener('load', start)

function start() {
  new MutationObserver(followTheme).observe(document.body, { attributeFilter: ['class'] })
  void addBehaviours().then(showPage)
}

/** VS Code only allows scripts of the extension here, and code that they import. */
async function addBehaviours() {
  const encoded = document.querySelector<HTMLElement>('.page-preview')?.dataset.behaviours
  if (!encoded) return
  const bytes = Uint8Array.from(atob(encoded), (character) => character.charCodeAt(0))
  for (const code of JSON.parse(new TextDecoder().decode(bytes)) as string[]) {
    try {
      const address = `data:text/javascript,${encodeURIComponent(code)}`
      const module = (await import(/* @vite-ignore */ address)) as { default: BlockBehaviour }
      addBlockBehaviour(module.default)
    } catch (error) {
      console.error('The behaviour of a block can’t be used:', error)
    }
  }
}

/** VS Code replaces changed parts of the page with the HTML of the engine. */
function showPage() {
  const page = document.querySelector('.page-preview .page')
  if (!page) return
  followTheme()
  page.querySelectorAll('.full-screen-open').forEach((button) => button.remove())
  addFullScreenButtons(page)
  showBlocks(page)
}

function followTheme() {
  const preview = document.querySelector('.page-preview')
  if (!preview) return
  const isDark = document.body.matches('.vscode-dark, .vscode-high-contrast:not(.vscode-high-contrast-light)')
  preview.classList.toggle('dark', isDark)
  // Pictures in full screen are outside of the preview.
  document.documentElement.classList.toggle('dark', isDark)
}

function handleClick(event: MouseEvent) {
  const page = document.querySelector('.page-preview .page')
  if (!page || handleBlockClick(event, page)) return
  void handleCopyClick(event)
  const picture = findClickedPicture(event)
  if (picture && isFullScreenButton(event.target)) openFullScreen(picture)

  const href = (event.target as Element).closest('a')?.getAttribute('href')
  const heading = href?.startsWith('#') && document.getElementById(decodeURIComponent(href.slice(1)))
  if (heading) revealElement(page, heading)
}
