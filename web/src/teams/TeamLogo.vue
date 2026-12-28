<script setup lang="ts">
// Falls back to the logo of the organisation.
import type { Team } from '../api'
import Avatar from '../ui/Avatar.vue'
import OrganisationLogo from '../ui/OrganisationLogo.vue'

defineProps<{ team?: Team; size: number }>()
</script>

<template>
  <Avatar v-if="team?.picture" :name="team.name" :picture="team.picture" :size="size" />
  <OrganisationLogo v-else :size="size" />
</template>
