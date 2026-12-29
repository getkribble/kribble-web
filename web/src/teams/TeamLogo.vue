<script setup lang="ts">
// Falls back to the logo of the organisation. The personal team has the picture of the user.
import type { Team } from '../api'
import { getPicture, me } from '../session'
import Avatar from '../ui/Avatar.vue'
import OrganisationLogo from '../ui/OrganisationLogo.vue'

defineProps<{ team?: Team; size: number }>()
</script>

<template>
  <Avatar
    v-if="team?.isPersonal"
    :name="me?.user?.name ?? ''"
    :picture="getPicture(me?.user?.userId)"
    is-person
    colour="var(--accent)"
    :size="size"
  />
  <Avatar v-else-if="team?.picture" :name="team.name" :picture="team.picture" :size="size" />
  <OrganisationLogo v-else :size="size" />
</template>
