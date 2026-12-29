<script setup lang="ts">
import SearchBox from './search/SearchBox.vue'
import { me } from './session'
import ShareDialog from './sharing/ShareDialog.vue'
import Dialog from './ui/Dialog.vue'
import Menu from './ui/Menu.vue'
import MessageList from './ui/MessageList.vue'
</script>

<template>
  <!-- The key recreates everything for another space. -->
  <RouterView :key="String($route.params.space)" />
  <template v-if="me?.user">
    <SearchBox />
    <ShareDialog />
  </template>
  <Menu />
  <Dialog />
  <MessageList />
</template>
