<script setup lang="ts">
// Only for administrators.
import { onMounted, ref } from 'vue'
import { api, type TeamSize } from '../api'
import { formatCount } from '../format'
import { loadMe, me, organisationName } from '../session'
import { addTeam } from '../teams/add-team'
import { showMessage } from '../ui/messages'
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
]

const newName = ref(me.value?.organisation.name ?? '')
const teams = ref<TeamSize[]>([])

onMounted(async () => {
  teams.value = await api.getAllTeams()
})

async function rename() {
  await api.renameOrganisation(newName.value)
  await loadMe()
  showMessage('Saved.')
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
