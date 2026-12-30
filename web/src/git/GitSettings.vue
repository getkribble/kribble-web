<script setup lang="ts">
import { Folder, GitBranch as BranchIcon } from '@lucide/vue'
import { computed, reactive, ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import { copyText } from '../page-ui'
import type { GitBranch, GitConnection } from '../api'
import { formatCount, formatTimeAgo } from '../format'
import { isInFolder, joinPath } from '../paths'
import { router } from '../router'
import { useSpace } from '../space/space'
import { showMessage } from '../ui/messages'
import { openConfirmation } from '../ui/open-dialog'
import { confirmAndDisconnect, fetchNow } from './git-actions'
import { getRepositoryName } from './git-state'

const space = useSpace()
const { allowedAddresses } = space.git

const connections = computed(() =>
  space.git.connections.value.map((connection) => ({
    connection,
    mainBranch: connection.branches.find((branch) => branch.isMain)!,
  })))

// ---- the form ----

const EMPTY_FORM = { address: '', repositoryFolder: '', branch: '', folder: '', isMainReadOnly: false, commitMessage: '' }
const isFormOpen = ref(false)
const isSaving = ref(false)
/** Null for a new connection. */
const editedConnection = ref<GitConnection | null>(null)
const form = reactive({ ...EMPTY_FORM })

function openForm(connection: GitConnection | null, folder = '') {
  editedConnection.value = connection
  Object.assign(form, EMPTY_FORM, { folder })
  if (connection) {
    form.isMainReadOnly = connection.isMainReadOnly
    form.commitMessage = connection.commitMessage
  }
  isFormOpen.value = true
}

/** ?connect=guides opens the form for a new connection of this folder. */
const route = useRoute()
watch([() => route.query.connect, allowedAddresses], async ([folder]) => {
  if (typeof folder !== 'string' || !allowedAddresses.value) return
  openForm(null, folder)
  await router.replace({ hash: route.hash })
}, { immediate: true })

/** Leaves out the title page that every new folder has. */
function countPages(folder: string) {
  return space.notes.value.filter(({ path, hasOnlyTitle }) => {
    const isTitlePage = hasOnlyTitle && path === joinPath(folder, 'index.md')
    return isInFolder(path, folder) && !isTitlePage
  }).length
}

function confirmReplacement(folder: string, pageCount: number) {
  return openConfirmation({
    title: `Replace the pages in ${folder || 'this space'}?`,
    text: `${formatCount(pageCount, 'page')} will be moved to the trash, and replaced with the pages of the repository.`,
    button: 'Replace pages',
    isDangerous: true,
  })
}

async function save() {
  const { isMainReadOnly, commitMessage } = form
  const folder = form.folder.trim().replace(/^\/+|\/+$/g, '')
  const pageCount = editedConnection.value ? 0 : countPages(folder)
  if (pageCount > 0 && !(await confirmReplacement(folder, pageCount))) return

  isSaving.value = true
  try {
    if (editedConnection.value) await space.api.changeConnection(editedConnection.value.id, { isMainReadOnly, commitMessage })
    else await space.api.connectRepository({ ...form, folder, isReplacingPages: pageCount > 0 })
    await space.load()
    isFormOpen.value = false
  } finally {
    isSaving.value = false
  }
}

const submitLabel = computed(() => {
  if (editedConnection.value) return isSaving.value ? 'Saving…' : 'Save'
  return isSaving.value ? 'Connecting…' : 'Connect'
})

// ---- the list ----

function describeState(branch: GitBranch) {
  if (branch.isSyncing) return 'Syncing…'
  if (branch.error) return `Last sync failed: ${branch.error}`
  const checked = branch.checkedAt ? `Synced ${formatTimeAgo(branch.checkedAt)}` : 'Not synced yet'
  const count = branch.uncommittedPaths.length
  return count > 0 ? `${checked} · ${formatCount(count, 'page')} not in git yet` : checked
}

function describeWebhook({ webhookReceivedAt }: GitConnection) {
  if (webhookReceivedAt) return `Last webhook ${formatTimeAgo(webhookReceivedAt)}`
  return 'No webhook received yet. Checking for changes every hour.'
}

async function copyWebhookAddress() {
  await copyText(`${location.origin}/api/git/webhook`)
  showMessage('Webhook URL copied.')
}
</script>

<template>
  <form v-if="isFormOpen" class="sheet" @submit.prevent="save">
    <div v-if="editedConnection">
      <h2>{{ editedConnection.folder || 'The whole space' }}</h2>
      <p class="quiet">{{ editedConnection.address }}</p>
    </div>
    <div v-else class="stack">
      <label class="field">
        Repository URL
        <input v-model="form.address" class="input" :placeholder="`${allowedAddresses![0]}/example`" required />
        <small>This server allows repositories from {{ allowedAddresses!.join(' and ') }}. An administrator can add others.</small>
      </label>
      <label class="field">
        Folder in the repository
        <input v-model="form.repositoryFolder" class="input" placeholder="docs" />
        <small>Markdown pages in this folder are synced, with the files they use. Leave blank for the whole repository.</small>
      </label>
      <label class="field">
        Branch
        <input v-model="form.branch" class="input" placeholder="Default branch" />
        <small>The branch shown to everyone. Leave blank for the default branch of the repository, such as main or master.</small>
      </label>
      <label class="field">
        Folder in this space
        <input v-model="form.folder" class="input" placeholder="backend" />
        <small>Its pages are replaced with those of the repository. Leave blank for the whole space.</small>
      </label>
    </div>
    <div class="stack">
      <label class="field">
        <span class="row"><input v-model="form.isMainReadOnly" type="checkbox" />Protected branch</span>
        <small>Pages are read-only. Changes are made on other branches and merged with a pull request.</small>
      </label>
      <label class="field">
        Commit message
        <textarea v-model="form.commitMessage" class="input" rows="2" placeholder="docs: {{change}}" />
        <small v-pre>
          <code>{{Change}}</code> is what was saved, such as “Update Setup guide”, and <code>{{change}}</code> starts it in lowercase.
          <code>{{Author}}</code> and <code>{{Branch}}</code> are also available. Leave blank for <code>{{Change}}</code>.
        </small>
      </label>
    </div>
    <footer>
      <button type="button" class="button cancel" @click="isFormOpen = false">Cancel</button>
      <button class="button primary" :disabled="isSaving">{{ submitLabel }}</button>
    </footer>
  </form>

  <section v-else class="sheet">
    <div v-if="connections.length === 0 && allowedAddresses">
      <p v-if="allowedAddresses.length > 0" class="quiet">
        No repositories connected. Connect one to sync its pages with a folder in this space.
      </p>
      <p v-else class="quiet">
        No git host is configured for this team. An administrator can add one under GitHosts in the server settings.
      </p>
    </div>
    <ul v-else class="rows">
      <li v-for="{ connection, mainBranch } in connections" :key="connection.id">
        <div class="row">
          <span class="grow">
            <strong>{{ connection.folder || 'The whole space' }}</strong>
            <span class="source">
              <a :href="connection.address" :title="connection.address" target="_blank" rel="noopener">{{ getRepositoryName(connection) }}</a>
              <span title="Branch"><BranchIcon class="icon small" />{{ mainBranch.name }}{{ mainBranch.isReadOnly ? ' (protected)' : '' }}</span>
              <span v-if="connection.repositoryFolder" title="Folder in the repository"><Folder class="icon small" />{{ connection.repositoryFolder }}</span>
            </span>
            <span class="states">
              <span :class="{ failed: mainBranch.error && !mainBranch.isSyncing }" role="status">{{ describeState(mainBranch) }}</span>
              <span>{{ describeWebhook(connection) }}</span>
            </span>
          </span>
          <span class="actions">
            <button class="button" :disabled="mainBranch.isSyncing" @click="fetchNow(space, { connection, branch: mainBranch })">
              Fetch now
            </button>
            <button class="button" @click="openForm(connection)">Edit</button>
            <button class="bare danger" @click="confirmAndDisconnect(space, connection)">Disconnect</button>
          </span>
        </div>
        <details v-if="mainBranch.skippedFiles.length > 0">
          <summary>{{ formatCount(mainBranch.skippedFiles.length, 'file') }} skipped</summary>
          <ul>
            <li v-for="file in mainBranch.skippedFiles" :key="file.path"><code>{{ file.path }}</code> {{ file.reason }}</li>
          </ul>
        </details>
      </li>
    </ul>
    <footer v-if="allowedAddresses && allowedAddresses.length > 0">
      <button class="bare" title="Add this URL as a webhook at the git host, with the secret from the server settings" @click="copyWebhookAddress">
        Copy webhook URL
      </button>
      <button class="button primary" @click="openForm(null)">Connect a repository</button>
    </footer>
  </section>
</template>

<style scoped>
.source, .states { display: flex; flex-wrap: wrap; gap: 0 0.9rem; margin-top: 0.2rem; font-size: 12.5px; color: var(--text-quiet); overflow-wrap: anywhere; }
.source { color: var(--text-soft); }
.source a:hover { color: var(--accent-text); text-decoration: underline; }
.source > span { display: inline-flex; align-items: center; gap: 0.3rem; }
.source .icon { width: 0.875rem; height: 0.875rem; }
.states .failed { color: var(--danger); }
input[type='checkbox'] { flex: none; accent-color: var(--accent); }
details { margin-top: 0.5rem; font-size: 12.5px; color: var(--text-quiet); }
details li { padding: 0.2rem 0 0 1rem; overflow-wrap: anywhere; }
code { font: 11.5px/1.6 var(--mono); color: var(--text-soft); }
.sheet > footer > .cancel { margin-left: 0; }
.sheet > footer > .bare { margin-left: -0.55rem; }
</style>
