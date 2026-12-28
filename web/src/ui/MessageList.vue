<script setup lang="ts">
import { messages } from './messages'
</script>

<template>
  <TransitionGroup tag="div" name="message" class="messages" role="status">
    <p v-for="message in messages" :key="message.id" :class="{ error: message.isError }">{{ message.text }}</p>
  </TransitionGroup>
</template>

<style scoped>
.messages {
  position: fixed;
  z-index: 10;
  bottom: 1.5rem;
  left: 50%;
  display: grid;
  gap: 0.5rem;
  justify-items: center;
  width: max-content;
  max-width: calc(100vw - 2rem);
  translate: -50%;
}

/* Above the buttons of an open editor. */
body:has(.save-bar) .messages { bottom: 5.5rem; }

.messages p {
  padding: 0.55rem 1rem;
  border-radius: 0.65rem;
  background: #292524;
  font-size: 13px;
  color: #fafaf9;
  box-shadow: var(--shadow);
}

.message-enter-active, .message-leave-active { transition: opacity 0.18s, transform 0.18s ease-out; }
.message-enter-from, .message-leave-to { opacity: 0; transform: translateY(8px); }
.messages p.error { background: #b91c1c; }
</style>
