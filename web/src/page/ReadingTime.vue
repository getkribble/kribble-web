<script setup lang="ts">
import { computed } from 'vue'

const props = defineProps<{ text: string }>()

const WORDS_PER_MINUTE = 200

const wordCount = computed(() => props.text.match(/[\p{L}\p{N}’'-]+/gu)?.length ?? 0)
const readingMinutes = computed(() => Math.max(1, Math.round(wordCount.value / WORDS_PER_MINUTE)))
</script>

<template>
  <span class="wide-only">
    {{ wordCount.toLocaleString() }} <i>words,</i> {{ readingMinutes }} <i>min read</i>
  </span>
</template>
