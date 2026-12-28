<script setup lang="ts">
// Falls back to the icon of the app.
import { me, organisationName } from '../session'
import Avatar from './Avatar.vue'

const { size } = defineProps<{ size: number }>()
</script>

<template>
  <Avatar v-if="me?.organisation.picture" :name="organisationName" :picture="me.organisation.picture" :size="size" />
  <img v-else class="logo" src="/icons/192.png" :width="size" :height="size" alt="" />
</template>

<style scoped>
.logo { flex: none; }
</style>
