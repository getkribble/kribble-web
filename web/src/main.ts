import '@fontsource-variable/inter/wght.css'
import '@fontsource-variable/inter/wght-italic.css'
import '@fontsource-variable/fraunces/full.css'
import '@fontsource-variable/fraunces/full-italic.css'
import '@fontsource-variable/jetbrains-mono'
import '@fontsource/ibm-plex-mono/latin-400.css'
import '@fontsource/ibm-plex-mono/latin-ext-400.css'
import '@kribble/engine/page-ui/page.css'
import '@kribble/blocks/page-ui/blocks.css'
import './ui/app.css'
import './editor/editor.css'
import { createApp } from 'vue'
import App from './App.vue'
import { showError } from './ui/messages'
import { router } from './router'
import { loadMe, me } from './session'
import { applyTheme } from './theme'

applyTheme()

await loadMe()

const addedBlocks = me.value?.blocks ?? []
if (addedBlocks.length > 0) {
  const { loadAddedBlocks } = await import('./added-blocks')
  await loadAddedBlocks(addedBlocks)
}

const app = createApp(App)
// Vue calls this for every error in a component, also in async event handlers. So event handlers
// don't have to show errors themselves.
app.config.errorHandler = (error) => {
  console.error(error)
  showError(error)
}
app.use(router).mount('#app')

// Without this the first page with code is laid out twice: before and after its font has loaded.
void document.fonts.load('1em "JetBrains Mono Variable"')
