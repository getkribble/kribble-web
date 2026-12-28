<script setup lang="ts">
// Administrators can open the settings of any team from their own settings.
import { computed, onMounted, reactive, ref, shallowRef } from 'vue'
import { copyText } from '../page-ui'
import { createTeamApi, type Team, type TeamMember } from '../api'
import { formatCount } from '../format'
import { router } from '../router'
import { getPicture, me } from '../session'
import Avatar from '../ui/Avatar.vue'
import { showMessage } from '../ui/messages'
import { openConfirmation, openDialog } from '../ui/open-dialog'
import PicturePicker from '../ui/PicturePicker.vue'
import Select from '../ui/Select.vue'
import SettingsLayout, { type SettingsSection } from '../ui/SettingsLayout.vue'
import TeamLogo from './TeamLogo.vue'
import { loadOverview } from './teams-and-spaces'
import TemplateSettings from './TemplateSettings.vue'

const props = defineProps<{ team: string }>()
const teamApi = createTeamApi(props.team)

const team = shallowRef<Team>()
const canManage = computed(() => !!team.value?.isOwner || !!me.value?.user?.isAdmin)

const PEOPLE: SettingsSection = {
  id: 'people',
  name: 'People',
  description: 'Members can use the team’s spaces, with the access set in each space.',
}
const TEMPLATES: SettingsSection = {
  id: 'templates',
  name: 'Word templates',
  description: 'Templates for exporting pages of the team’s spaces to Word.',
}
const GENERAL: SettingsSection = { id: 'general', name: 'General', description: 'The team’s picture and name.' }
const sections = computed(() => (canManage.value ? [PEOPLE, TEMPLATES, GENERAL] : [PEOPLE]))

onMounted(async () => {
  await loadTeam()
  await loadMembers()
})

async function loadTeam() {
  team.value = await teamApi.getTeam()
  form.name = team.value.name
}

// ---- people ----

const PLACE_CHOICES = [
  { value: 'member', label: 'Member' },
  { value: 'owner', label: 'Owner' },
]
const PLACE_HINT = 'Owners also manage people, Word templates and the spaces that the team can see.'

const members = ref<TeamMember[]>([])

async function loadMembers() {
  members.value = await teamApi.getMembers()
}

async function addMember() {
  const values = await openDialog({
    title: 'Add member',
    button: 'Add',
    fields: [
      { name: 'email', label: 'Email address' },
      { name: 'place', label: 'As', choices: PLACE_CHOICES, hint: PLACE_HINT },
    ],
  })
  if (!values) return

  await teamApi.setMember(values.email!, values.place === 'owner')
  await loadMembers()
}

async function copyInviteLink() {
  const values = await openDialog({
    title: 'Invite by link',
    text: 'The link creates an account and adds it to the team. It works once and expires after a week.',
    button: 'Copy link',
    fields: [{ name: 'place', label: 'As', choices: PLACE_CHOICES, hint: PLACE_HINT }],
  })
  if (!values) return

  const { invite } = await teamApi.addInvite(values.place === 'owner')
  await copyText(`${location.origin}/sign-in?invite=${invite}`)
  showMessage('Invite link copied.')
}

async function changePlace(member: TeamMember, place: string) {
  await teamApi.setMember(member.email, place === 'owner')
  await Promise.all([loadTeam(), loadMembers()]) // the user may have changed their own role
}

function isUser(member: TeamMember) {
  return member.userId === me.value?.user?.userId
}

async function deleteMember(member: TeamMember) {
  const isLeaving = isUser(member)
  const isConfirmed = await openConfirmation({
    title: isLeaving ? `Leave ${team.value!.name}?` : `Remove ${member.name}?`,
    text: isLeaving
      ? 'You lose access to the team’s spaces. Spaces that only you manage are transferred to the team’s owners.'
      : 'This person loses access to the team’s spaces. Spaces that only they manage are transferred to you.',
    button: isLeaving ? 'Leave' : 'Remove',
    isDangerous: true,
  })
  if (!isConfirmed) return

  await teamApi.deleteMember(member.userId)
  if (isLeaving) await leavePage()
  else await loadMembers()
}

async function leavePage() {
  await loadOverview()
  await router.push('/')
}

// ---- the team itself ----

const form = reactive({ name: '' })

async function renameTeam() {
  await teamApi.renameTeam(form.name)
  await showChanges()
  showMessage('Saved.')
}

async function showChanges() {
  await Promise.all([loadTeam(), loadOverview()])
}

async function deleteTeam() {
  const isConfirmed = await openConfirmation({
    title: `Delete ${team.value!.name}?`,
    text: 'Its Word templates are deleted too. The accounts of its members are not affected.',
    button: 'Delete',
    isDangerous: true,
  })
  if (!isConfirmed) return

  await teamApi.deleteTeam()
  await leavePage()
}
</script>

<template>
  <SettingsLayout
    v-if="team"
    v-slot="{ section }"
    :owner="team.name"
    :picture="team.picture"
    back-address="/"
    :sections="sections"
  >
    <section v-if="section === 'people'" class="sheet">
      <ul class="rows">
        <li v-for="member in members" :key="member.userId" class="row">
          <Avatar :name="member.name" :picture="getPicture(member.userId)" is-person :size="30" />
          <span class="grow">
            <strong class="truncate">{{ member.name }}</strong>
            <span class="quiet truncate">{{ member.email }}</span>
          </span>
          <span v-if="canManage" class="actions">
            <Select
              :model-value="member.isOwner ? 'owner' : 'member'"
              :choices="PLACE_CHOICES"
              :name="`Role of ${member.name}`"
              @update:model-value="changePlace(member, $event)"
            />
            <button class="bare danger" @click="deleteMember(member)">{{ isUser(member) ? 'Leave' : 'Remove' }}</button>
          </span>
          <button v-else-if="isUser(member)" class="bare danger" @click="deleteMember(member)">Leave</button>
          <span v-else class="meta">{{ member.isOwner ? 'owner' : 'member' }}</span>
        </li>
      </ul>
      <footer>
        <span>{{ formatCount(members.length, 'person', 'people') }}</span>
        <span v-if="canManage" class="actions">
          <button class="button" @click="copyInviteLink">Invite by link</button>
          <button class="button primary" @click="addMember">Add member</button>
        </span>
      </footer>
    </section>

    <TemplateSettings v-else-if="section === 'templates'" :team="team.slug" />

    <template v-else>
      <form class="sheet" @submit.prevent="renameTeam">
        <div class="stack">
          <PicturePicker :owner="`teams/${team.slug}`" :picture="team.picture" @changed="showChanges">
            <TeamLogo :team="team" :size="64" />
          </PicturePicker>
          <label class="field">Name <input v-model="form.name" class="input" required maxlength="100" /></label>
        </div>
        <footer>
          <span>Name in the server settings: <code>{{ team.slug }}</code></span>
          <button class="button primary">Save</button>
        </footer>
      </form>
      <section class="sheet dangerous">
        <div>
          <h2>Delete this team</h2>
          <p class="quiet">A team can only be deleted when it has no spaces.</p>
        </div>
        <footer>
          <span>This can’t be undone.</span>
          <button class="button danger" @click="deleteTeam">Delete the team</button>
        </footer>
      </section>
    </template>
  </SettingsLayout>
</template>

<style scoped>
code { font: 12px var(--mono); }
</style>
