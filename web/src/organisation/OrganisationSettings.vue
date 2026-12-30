<script setup lang="ts">
// Only for administrators.
import { onMounted, ref } from 'vue'
import { api, type Administrator, type TeamSize } from '../api'
import { formatCount } from '../format'
import { router } from '../router'
import { getPicture, loadMe, me, organisationName } from '../session'
import { addTeam } from '../teams/add-team'
import Avatar from '../ui/Avatar.vue'
import { showMessage } from '../ui/messages'
import { openConfirmation, openDialog } from '../ui/open-dialog'
import OrganisationLogo from '../ui/OrganisationLogo.vue'
import PicturePicker from '../ui/PicturePicker.vue'
import SettingsLayout, { type SettingsSection } from '../ui/SettingsLayout.vue'

const SECTIONS: SettingsSection[] = [
  {
    id: 'general',
    name: 'General',
    description: 'The name and picture shown in the sidebar and on the sign-in page.',
  },
  {
    id: 'teams',
    name: 'Teams',
    description: 'Each team has its own members and spaces, hidden from other teams.',
  },
  {
    id: 'administrators',
    name: 'Administrators',
    description: 'Administrators manage the organisation, all teams and their members. They can’t see more pages than others.',
  },
]

const newName = ref(me.value?.organisation.name ?? '')
const teams = ref<TeamSize[]>([])
const administrators = ref<Administrator[]>([])

onMounted(async () => {
  await Promise.all([loadTeams(), loadAdministrators()])
})

async function loadTeams() {
  teams.value = await api.getAllTeams()
}

async function loadAdministrators() {
  administrators.value = await api.getAdministrators()
}

async function rename() {
  await api.renameOrganisation(newName.value)
  await loadMe()
  showMessage('Saved.')
}

async function addAdministrator() {
  const values = await openDialog({
    title: 'Add administrator',
    button: 'Add',
    fields: [{ name: 'email', label: 'Email address', hint: 'The person needs an account.' }],
  })
  if (!values?.email) return

  await api.addAdministrator(values.email)
  await loadAdministrators()
}

async function deleteAdministrator(administrator: Administrator) {
  const isUser = administrator.userId === me.value?.user?.userId
  const isConfirmed = await openConfirmation({
    title: isUser ? 'Give up the administrator role?' : `Remove ${administrator.name} as administrator?`,
    text: isUser
      ? 'Another administrator can give it back to you. Your account and teams are not affected.'
      : 'The account and its teams are not affected.',
    button: 'Remove',
    isDangerous: true,
  })
  if (!isConfirmed) return

  await api.deleteAdministrator(administrator.userId)
  if (isUser) {
    await loadMe()
    await router.push('/')
  } else {
    await loadAdministrators()
  }
}
</script>

<template>
  <SettingsLayout
    v-slot="{ section }"
    :owner="organisationName"
    :picture="me?.organisation.picture"
    back-address="/"
    :sections="SECTIONS"
  >
    <form v-if="section === 'general'" class="sheet" @submit.prevent="rename">
      <div class="stack">
        <PicturePicker owner="organisation" :picture="me?.organisation.picture" @changed="loadMe">
          <OrganisationLogo :size="64" />
        </PicturePicker>
        <label class="field">
          Name
          <input v-model="newName" class="input" maxlength="100" :placeholder="me?.product" />
        </label>
      </div>
      <footer>
        <span>Default: {{ me?.product }}</span>
        <button class="button primary">Save</button>
      </footer>
    </form>

    <section v-else-if="section === 'teams'" class="sheet">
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

    <section v-else class="sheet">
      <ul class="rows">
        <li v-for="administrator in administrators" :key="administrator.userId" class="row">
          <Avatar :name="administrator.name" :picture="getPicture(administrator.userId)" is-person :size="30" />
          <span class="grow">
            <strong class="truncate">{{ administrator.name }}</strong>
            <span class="quiet truncate">{{ administrator.email }}</span>
          </span>
          <button v-if="administrators.length > 1" class="bare danger" @click="deleteAdministrator(administrator)">Remove</button>
        </li>
      </ul>
      <footer>
        <span>{{ formatCount(administrators.length, 'administrator') }}</span>
        <button class="button primary" @click="addAdministrator">Add administrator</button>
      </footer>
    </section>
  </SettingsLayout>
</template>
