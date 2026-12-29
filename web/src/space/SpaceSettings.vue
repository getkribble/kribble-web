<script setup lang="ts">
import { ExternalLink } from '@lucide/vue'
import { computed, onMounted, reactive, ref } from 'vue'
import { copyText } from '../page-ui'
import { createTeamApi, type Member, type Role, type Site } from '../api'
import { formatCount } from '../format'
import GitSettings from '../git/GitSettings.vue'
import { router } from '../router'
import { getPicture, me } from '../session'
import SiteForm from '../sites/SiteForm.vue'
import { describeSiteStatus, isBuilding, useSites } from '../sites/sites'
import { loadOverview, teams } from '../teams/teams-and-spaces'
import Avatar from '../ui/Avatar.vue'
import { showMessage } from '../ui/messages'
import { openConfirmation, openDialog } from '../ui/open-dialog'
import Select from '../ui/Select.vue'
import SettingsLayout, { type SettingsSection } from '../ui/SettingsLayout.vue'
import { TEAM_ROLE_CHOICES } from './add-space'
import { useSpace } from './space'

const space = useSpace()

const sections = computed(() => {
  const sitesSection = { id: 'sites', name: 'Sites', description: 'Publish the space or a folder as a website.' }
  // A git branch has the other settings from its space.
  if (space.details.value!.parent) return [sitesSection]

  if (space.details.value!.isPersonal) {
    return [{ id: 'general', name: 'General', description: 'The name of the space, and moving it to a team.' }]
  }

  const visibleSections: SettingsSection[] = []
  if (space.isOwner.value) {
    visibleSections.push({ id: 'general', name: 'General', description: 'The name of the space and the team’s access.' })
  }
  visibleSections.push({ id: 'people', name: 'People', description: 'Team members with additional access, and guests from outside the team.' })
  if (space.isOwner.value) {
    visibleSections.push({ id: 'git', name: 'Git', description: 'Folders synced with git repositories.' })
  }
  if (space.canWrite.value) visibleSections.push(sitesSection)
  return visibleSections
})

// The overview has the teams. The sidebar, which usually loads it, isn't on this screen.
onMounted(() => Promise.all([loadOverview(), loadMembers(), loadSites()]))

// ---- the space itself ----

const form = reactive({
  name: space.details.value!.name,
  team: space.details.value!.team,
  teamRole: space.details.value!.teamRole,
})

/** The space's own team, and those that the user is in. A space can't move from a team to the personal ones. */
const teamChoices = computed(() =>
  teams.value
    .filter((team) => (team.isMember && !team.isPersonal) || team.slug === space.details.value!.team)
    .map((team) => ({ value: team.slug, label: team.name })))
const willBePersonal = computed(() => space.details.value!.isPersonal && form.team === space.details.value!.team)
const team = computed(() => teams.value.find((team) => team.slug === space.details.value!.team))

async function saveSpace() {
  await space.api.updateSpace(form)
  await space.load()
  showMessage('Saved.')
}

async function deleteSpace() {
  const { name } = space.details.value!
  const values = await openDialog({
    title: `Delete ${name}?`,
    text: 'All pages, files and sites will be permanently deleted. Enter the name of the space to confirm.',
    button: 'Delete permanently',
    isDangerous: true,
    fields: [{ name: 'name', label: 'Name' }],
  })
  if (values?.name !== name) return

  await space.api.deleteSpace()
  await router.push('/')
}

// ---- people ----

const ROLE_CHOICES: { value: Role; label: string }[] = [
  { value: 'reader', label: 'Read' },
  { value: 'writer', label: 'Read and write' },
  { value: 'owner', label: 'Manage' },
]

/** "Read and write" */
function describeRole(teamRole: Role) {
  return TEAM_ROLE_CHOICES.find((choice) => choice.value === teamRole)!.label
}

const members = ref<Member[]>([])

async function loadMembers() {
  members.value = await space.api.getMembers()
}

async function addMember() {
  const values = await openDialog({
    title: 'Add person',
    button: 'Add',
    fields: [
      { name: 'email', label: 'Email address' },
      { name: 'role', label: 'Access', choices: ROLE_CHOICES },
    ],
  })
  if (!values) return

  await space.api.setMember(values.email!, values.role as Role)
  await loadMembers()
}

async function changeRole(member: Member, role: Role) {
  await space.api.setMember(member.email, role)
  await loadMembers()
}

async function deleteMember(member: Member) {
  await space.api.deleteMember(member.userId)
  await loadMembers()
}

const TEAM_MEMBER = 'member'
const GUEST_CHOICES: { value: Role; label: string }[] = [
  { value: 'reader', label: 'Guest: read' },
  { value: 'writer', label: 'Guest: read and write' },
  { value: 'owner', label: 'Guest: manage' },
]
const canInviteToTeam = computed(() => !!team.value?.isOwner || !!me.value?.user?.isAdmin)

async function copyInviteLink() {
  const { name: teamName, slug: teamSlug } = team.value!
  const memberChoice = { value: TEAM_MEMBER, label: `Member of ${teamName}` }
  const values = await openDialog({
    title: 'Invite by link',
    text: 'The link creates an account. It works once and expires after a week.',
    button: 'Copy link',
    fields: [
      {
        name: 'role',
        label: 'As',
        choices: canInviteToTeam.value ? [memberChoice, ...GUEST_CHOICES] : GUEST_CHOICES,
        hint: canInviteToTeam.value
          ? 'Members can use the team’s spaces. Guests are people from outside, and only have access to this space.'
          : 'Guests are people from outside, and only have access to this space. Team members are invited by team owners.',
      },
    ],
  })
  if (!values) return

  const { invite } = values.role === TEAM_MEMBER
    ? await createTeamApi(teamSlug).addInvite(false)
    : await space.api.addInvite(values.role as Role)
  await copyText(`${location.origin}/sign-in?invite=${invite}`)
  showMessage('Invite link copied.')
}

// ---- sites ----

const { sites, canPublish, targets, generators, loadSites } = useSites(space)

const isSiteFormOpen = ref(false)
/** Undefined for a new site. */
const editedSite = ref<Site>()

function openSiteForm(site?: Site) {
  editedSite.value = site
  isSiteFormOpen.value = true
}

async function onSiteSaved() {
  isSiteFormOpen.value = false
  await loadSites()
}

async function buildSite(site: Site) {
  await space.api.buildSite(site.id)
  await loadSites()
}

async function deleteSite(site: Site) {
  const isConfirmed = await openConfirmation({
    title: `Unpublish ${site.settings.title}?`,
    text: 'The website goes offline. The pages in the space are not affected.',
    button: 'Unpublish',
    isDangerous: true,
  })
  if (!isConfirmed) return

  await space.api.deleteSite(site.id)
  await loadSites()
}

/** "https://docs.example.com/ · at Production · from guides" */
function describeSitePlace(site: Site) {
  const parts = [site.address || site.slug]
  if (site.target) parts.push(`at ${site.target}`)
  if (site.folder) parts.push(`from ${site.folder}`)
  return parts.join(' · ')
}
</script>

<template>
  <SettingsLayout
    v-slot="{ section }"
    :owner="space.details.value!.name"
    :back-address="`/s/${space.slug}/`"
    :sections="sections"
  >
    <template v-if="section === 'general'">
      <form class="sheet" @submit.prevent="saveSpace">
        <div class="stack">
          <label class="field">Name <input v-model="form.name" class="input" required /></label>
          <label v-if="teamChoices.length > 1" class="field">
            Team
            <Select v-model="form.team" :choices="teamChoices" />
            <small v-if="space.details.value!.isPersonal">
              Only you can open this space. Select a team to share it with its members. It can’t become personal again.
            </small>
          </label>
          <label v-if="!willBePersonal" class="field">
            Team access
            <Select v-model="form.teamRole" :choices="TEAM_ROLE_CHOICES" />
            <small>
              Team owners can manage every space that the team can see. Additional access is set under People.
            </small>
          </label>
        </div>
        <footer>
          <span />
          <button class="button primary">Save</button>
        </footer>
      </form>
      <section class="sheet dangerous">
        <div>
          <h2>Delete this space</h2>
          <p class="quiet">Permanently deletes all pages, files and sites in this space.</p>
        </div>
        <footer>
          <span>This can’t be undone.</span>
          <button class="button danger" @click="deleteSpace">Delete the space</button>
        </footer>
      </section>
    </template>

    <section v-else-if="section === 'people'" class="sheet">
      <div v-if="team">
        <p class="quiet">
          Access for everyone in
          <RouterLink v-if="team.isMember" :to="`/teams/${team.slug}`" class="team">{{ team.name }}</RouterLink>
          <template v-else>{{ team.name }}</template>: {{ describeRole(space.details.value!.teamRole) }}
        </p>
      </div>
      <ul class="rows">
        <li v-for="member in members" :key="member.userId" class="row">
          <Avatar :name="member.name" :picture="getPicture(member.userId)" is-person :size="30" />
          <span class="grow">
            <strong class="truncate">{{ member.name }}</strong>
            <span class="quiet truncate">{{ member.email }}</span>
          </span>
          <span v-if="space.isOwner.value" class="actions">
            <Select
              :model-value="member.role"
              :choices="ROLE_CHOICES"
              :name="`Access for ${member.name}`"
              @update:model-value="changeRole(member, $event)"
            />
            <button class="bare danger" @click="deleteMember(member)">Remove</button>
          </span>
          <span v-else class="meta">{{ member.role }}</span>
        </li>
      </ul>
      <footer>
        <span>{{ formatCount(members.length, 'person', 'people') }}</span>
        <span v-if="space.isOwner.value" class="actions">
          <button class="button" :disabled="!team" @click="copyInviteLink">Invite by link</button>
          <button class="button primary" @click="addMember">Add person</button>
        </span>
      </footer>
    </section>

    <GitSettings v-else-if="section === 'git'" />

    <SiteForm
      v-else-if="isSiteFormOpen"
      :site="editedSite"
      :targets="targets"
      :generators="generators"
      @saved="onSiteSaved"
      @cancel="isSiteFormOpen = false"
    />
    <section v-else class="sheet">
      <div v-if="!canPublish"><p class="quiet">Publishing isn’t set up on this server.</p></div>
      <div v-else-if="sites.length === 0"><p class="quiet">No sites yet.</p></div>
      <ul v-else class="rows">
        <li v-for="site in sites" :key="site.id">
          <div class="row">
            <span class="grow">
              <a
                v-if="site.build > 0 && site.address"
                :href="site.address"
                target="_blank"
                rel="noopener"
                class="address"
              >
                <strong>{{ site.settings.title }}</strong><ExternalLink class="icon tiny" />
              </a>
              <strong v-else>{{ site.settings.title }}</strong>
              <span class="meta">{{ describeSitePlace(site) }}</span>
              <span class="status" :class="{ busy: isBuilding(site), failed: site.status === 'failed' }" role="status">
                <span v-if="isBuilding(site)" class="spinner" />{{ describeSiteStatus(site) }}
              </span>
            </span>
            <span v-if="space.isOwner.value" class="actions">
              <button class="button" :disabled="isBuilding(site)" @click="buildSite(site)">
                {{ site.build > 0 ? 'Publish again' : 'Publish' }}
              </button>
              <button class="bare" @click="openSiteForm(site)">Edit</button>
              <button class="bare danger" @click="deleteSite(site)">Unpublish</button>
            </span>
          </div>
          <pre v-if="site.status === 'failed'" class="log">{{ site.log }}</pre>
        </li>
      </ul>
      <footer v-if="canPublish && space.isOwner.value">
        <span>{{ formatCount(sites.length, 'site') }}</span>
        <button class="button primary" @click="openSiteForm()">Publish a site</button>
      </footer>
    </section>
  </SettingsLayout>
</template>

<style scoped>
.team { text-decoration: underline; text-underline-offset: 3px; }
.address { display: inline-flex; align-items: center; gap: 0.35rem; }
.address:hover { color: var(--accent-text); }

.status {
  display: flex;
  align-items: center;
  gap: 0.45rem;
  margin-top: 0.15rem;
  font-size: 12.5px;
  color: var(--text-quiet);
}

.status.busy { color: var(--accent-text); }
.status.failed { color: var(--danger); }

.spinner {
  flex: none;
  width: 0.8rem;
  height: 0.8rem;
  border: 2px solid color-mix(in srgb, currentColor 25%, transparent);
  border-top-color: currentColor;
  border-radius: 50%;
  animation: turn 0.8s linear infinite;
}

@keyframes turn {
  to { rotate: 1turn; }
}

button:disabled { opacity: 0.45; pointer-events: none; }

.log {
  max-height: 16rem;
  margin: 0.75rem 0 0;
  padding: 0.75rem 1rem;
  overflow: auto;
  border-radius: 0.5rem;
  background: color-mix(in srgb, var(--danger) 7%, transparent);
  font: 11.5px/1.6 var(--mono);
  white-space: pre-wrap;
  overflow-wrap: anywhere;
}
</style>
