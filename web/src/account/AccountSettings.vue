<script setup lang="ts">
import { computed, onMounted, reactive, ref } from 'vue'
import { type AccessToken, api, type TeamSize } from '../api'
import { formatCount, formatTimeAgo } from '../format'
import { router } from '../router'
import { getPicture, loadMe, me, signOut } from '../session'
import { createSlug } from '../space/add-space'
import Avatar from '../ui/Avatar.vue'
import { showMessage } from '../ui/messages'
import { openConfirmation, openDialog } from '../ui/open-dialog'
import OrganisationLogo from '../ui/OrganisationLogo.vue'
import PicturePicker from '../ui/PicturePicker.vue'
import SettingsLayout, { type SettingsSection } from '../ui/SettingsLayout.vue'

const USER_SECTIONS: SettingsSection[] = [
  { id: 'account', name: 'Account', description: 'Your picture and password.' },
  {
    id: 'tokens',
    name: 'CLI and agents',
    description:
      'Access for agents, the command line and editor extensions. ' +
      'A token has the same access as you, except to accounts, members and sites.',
  },
]
const ADMIN_SECTIONS: SettingsSection[] = [
  {
    id: 'organisation',
    name: 'Organisation',
    description: 'The name and picture shown in the sidebar and on the sign-in page.',
  },
  {
    id: 'teams',
    name: 'Teams',
    description: 'Each team has its own members and spaces, hidden from other teams.',
  },
]

const userPicture = computed(() => getPicture(me.value?.user?.userId))
const isAdmin = computed(() => me.value?.user?.isAdmin ?? false)
const sections = computed(() => (isAdmin.value ? [...USER_SECTIONS, ...ADMIN_SECTIONS] : USER_SECTIONS))

onMounted(async () => {
  await loadTokens()
  if (isAdmin.value) await loadTeams()
})

// ---- account ----

const passwords = reactive({ current: '', next: '' })

async function changePassword() {
  await api.changePassword(passwords)
  showMessage('Password changed. Sign in again.')
  await leave()
}

async function leave() {
  try {
    await signOut()
  } finally {
    await router.push('/sign-in')
  }
}

// ---- access tokens ----

const tokens = ref<AccessToken[]>([])
/** The server shows a new token only once. */
const newToken = ref('')

async function loadTokens() {
  tokens.value = await api.getTokens()
}

async function addToken() {
  const values = await openDialog({
    title: 'New access token',
    button: 'Create',
    fields: [
      { name: 'name', label: 'Name', hint: 'Shown in the history of pages changed with this token.' },
      {
        name: 'access',
        label: 'Access',
        choices: [
          { value: 'read', label: 'Read' },
          { value: 'write', label: 'Read and write' },
        ],
      },
      {
        name: 'days',
        label: 'Expiration',
        choices: [
          { value: '90', label: '90 days' },
          { value: '365', label: '1 year' },
          { value: '', label: 'Never' },
        ],
      },
    ],
  })
  if (!values) return

  const { token } = await api.addToken({
    name: values.name!,
    canWrite: values.access === 'write',
    days: values.days ? Number(values.days) : undefined,
  })
  newToken.value = token
  await loadTokens()
}

async function deleteToken(token: AccessToken) {
  const isConfirmed = await openConfirmation({
    title: `Remove ${token.name}?`,
    text: 'Programs using this token will lose access.',
    button: 'Remove',
    isDangerous: true,
  })
  if (!isConfirmed) return

  try {
    await api.deleteToken(token.id)
  } finally {
    await loadTokens() // also after an error, because the token may already be gone
  }
}

function describeToken(token: AccessToken) {
  const access = token.canWrite ? 'reads and writes' : 'reads'
  const lastUse = token.lastUsedAt ? `used ${formatTimeAgo(token.lastUsedAt)}` : 'not used yet'
  return `${access} · ${lastUse}`
}

// ---- the organisation and its teams ----

const newOrganisationName = ref(me.value?.organisation.name ?? '')

async function renameOrganisation() {
  await api.renameOrganisation(newOrganisationName.value)
  await loadMe()
  showMessage('Saved.')
}

const teams = ref<TeamSize[]>([])

async function loadTeams() {
  teams.value = await api.getAllTeams()
}

async function addTeam() {
  const values = await openDialog({
    title: 'New team',
    button: 'Create',
    fields: [{ name: 'name', label: 'Name' }],
  })
  if (!values?.name) return

  const team = await api.addTeam(values.name, createSlug(values.name))
  await router.push(`/teams/${team.slug}`)
}
</script>

<template>
  <SettingsLayout
    v-slot="{ section }"
    :owner="me?.user?.name ?? ''"
    is-person
    :picture="userPicture"
    back-address="/"
    :sections="sections"
  >
    <template v-if="section === 'account'">
      <section class="sheet">
        <div class="stack">
          <div>
            <h2>{{ me?.user?.name }}</h2>
            <p class="quiet">{{ me?.user?.email }}</p>
          </div>
          <PicturePicker owner="me" :picture="userPicture" @changed="loadMe">
            <Avatar :name="me?.user?.name ?? ''" :picture="userPicture" is-person :size="64" colour="var(--accent)" />
          </PicturePicker>
        </div>
        <footer>
          <span>{{ isAdmin ? 'Administrator of this server' : '' }}</span>
          <button class="button" @click="leave">Sign out</button>
        </footer>
      </section>
      <form class="sheet" @submit.prevent="changePassword">
        <div class="stack">
          <div>
            <h2>Password</h2>
            <p class="quiet">Changing the password signs you out on all devices.</p>
          </div>
          <label class="field">
            Current password
            <input
              v-model="passwords.current"
              class="input"
              type="password"
              required
              autocomplete="current-password"
            />
          </label>
          <label class="field">
            New password
            <input
              v-model="passwords.next"
              class="input"
              type="password"
              required
              minlength="10"
              autocomplete="new-password"
            />
          </label>
        </div>
        <footer>
          <span>At least 10 characters.</span>
          <button class="button primary">Change password</button>
        </footer>
      </form>
    </template>

    <template v-else-if="section === 'tokens'">
      <section v-if="newToken" class="sheet">
        <div class="stack">
          <div>
            <h2>Your new token</h2>
            <p class="quiet">Copy the token now. It won’t be shown again.</p>
          </div>
          <code class="secret">{{ newToken }}</code>
        </div>
      </section>
      <section class="sheet">
        <div>
          <h2>Access tokens</h2>
          <p class="quiet">Create a separate token for each program, so that each can be removed individually.</p>
        </div>
        <ul v-if="tokens.length > 0" class="rows">
          <li v-for="token in tokens" :key="token.id" class="row">
            <span class="grow">
              <strong>{{ token.name }}</strong>
              <span class="meta">{{ describeToken(token) }}</span>
            </span>
            <button class="bare danger" @click="deleteToken(token)">Remove</button>
          </li>
        </ul>
        <footer>
          <span>{{ formatCount(tokens.length, 'token') }}</span>
          <button class="button primary" @click="addToken">New token</button>
        </footer>
      </section>
    </template>

    <form v-else-if="section === 'organisation'" class="sheet" @submit.prevent="renameOrganisation">
      <div class="stack">
        <PicturePicker owner="organisation" :picture="me?.organisation.picture" @changed="loadMe">
          <OrganisationLogo :size="64" />
        </PicturePicker>
        <label class="field">
          Name
          <input v-model="newOrganisationName" class="input" maxlength="100" :placeholder="me?.product" />
        </label>
      </div>
      <footer>
        <span>Default: {{ me?.product }}</span>
        <button class="button primary">Save</button>
      </footer>
    </form>

    <section v-else class="sheet">
      <ul class="rows">
        <li v-for="team in teams" :key="team.slug" class="row">
          <span class="grow">
            <strong>{{ team.name }}</strong>
            <span class="meta">
              {{ formatCount(team.members, 'person', 'people') }} · {{ formatCount(team.spaces, 'space') }}
            </span>
          </span>
          <RouterLink :to="`/teams/${team.slug}`" class="button">Settings</RouterLink>
        </li>
      </ul>
      <footer>
        <span>{{ formatCount(teams.length, 'team') }}</span>
        <button class="button primary" @click="addTeam">New team</button>
      </footer>
    </section>
  </SettingsLayout>
</template>

<style scoped>
code { font: 12px var(--mono); }

.secret {
  padding: 0.75rem 1rem;
  border-radius: 0.5rem;
  background: var(--hover);
  font-size: 13px;
  overflow-wrap: anywhere;
  user-select: all;
}
</style>
