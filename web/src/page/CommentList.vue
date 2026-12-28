<script setup lang="ts">
import { Bot, CircleCheck, RotateCcw, Trash2, X } from '@lucide/vue'
import { computed, ref, watch } from 'vue'
import type { Comment } from '../api'
import { renderHtml } from '../engine'
import { formatDateTime, formatTimeAgo } from '../format'
import { getPicture, me } from '../session'
import { useSpace } from '../space/space'
import Avatar from '../ui/Avatar.vue'
import { openConfirmation } from '../ui/open-dialog'
import { vPageHtml } from './page-html'

const props = defineProps<{
  path: string
  /** Text of the page to quote in a new comment. */
  quote: string
}>()
const emit = defineEmits<{ openCountChange: [count: number]; close: [] }>()
const space = useSpace()

const vFocus = { mounted: (input: HTMLElement) => input.focus() }

// ---- the threads ----

const comments = ref<Comment[]>([])
const showResolved = ref(false)

const allThreads = computed(() => {
  const firstComments = comments.value.filter((comment) => !comment.replyTo)
  return firstComments.map((comment) => ({
    comment,
    replies: comments.value.filter((reply) => reply.replyTo === comment.id),
  }))
})
const visibleThreads = computed(() =>
  allThreads.value.filter(({ comment }) => showResolved.value || !comment.resolvedAt))
const resolvedCount = computed(() => comments.value.filter((comment) => comment.resolvedAt).length)

async function load() {
  comments.value = await space.api.getComments(props.path)
  emit('openCountChange', allThreads.value.filter(({ comment }) => !comment.resolvedAt).length)
}
watch(() => props.path, load, { immediate: true })

function render(comment: Comment) {
  return renderHtml(comment.text, space.getPageLocation(props.path))
}

// ---- writing ----

const newComment = ref('')
const reply = ref('')
const replyToId = ref<string | null>(null)

watch(() => props.quote, (quote) => {
  if (!quote) return
  const quotedLines = quote.split('\n').map((line) => `> ${line}`)
  newComment.value = `${quotedLines.join('\n')}\n\n`
}, { immediate: true })

const isSending = ref(false)

async function addComment() {
  const isSent = await send({ text: newComment.value })
  if (isSent) newComment.value = ''
}

async function addReply(commentId: string) {
  const isSent = await send({ text: reply.value, replyTo: commentId })
  if (!isSent) return
  reply.value = ''
  replyToId.value = null
}

/** False when there is nothing to send, or while the comment is being sent already. */
async function send(comment: { text: string; replyTo?: string }) {
  if (isSending.value || !comment.text.trim()) return false
  isSending.value = true
  try {
    await space.api.addComment(props.path, comment)
    await load()
    return true
  } finally {
    isSending.value = false
  }
}

async function toggleResolved(comment: Comment) {
  await space.api.setCommentResolved(props.path, comment.id, !comment.resolvedAt)
  await load()
}

async function remove(id: string) {
  const isConfirmed = await openConfirmation({ title: 'Delete this comment?', button: 'Delete', isDangerous: true })
  if (!isConfirmed) return
  await space.api.deleteComment(props.path, id)
  await load()
}
</script>

<template>
  <section class="comments" aria-label="Comments">
    <header class="top">
      <h2>Comments</h2>
      <label v-if="resolvedCount > 0" class="row">
        <input v-model="showResolved" type="checkbox" /> {{ resolvedCount }} done
      </label>
      <span class="grow" />
      <button class="bare square" title="Close the comments" @click="emit('close')"><X class="icon small" /></button>
    </header>

    <div class="threads">
      <p v-if="visibleThreads.length === 0" class="quiet empty">
        No comments yet. Select text on the page to quote it.
      </p>
      <article
        v-for="{ comment: firstComment, replies } in visibleThreads"
        :key="firstComment.id"
        class="thread"
        :class="{ resolved: firstComment.resolvedAt }"
      >
        <div v-for="(comment, i) in [firstComment, ...replies]" :key="comment.id" class="comment">
          <header>
            <Avatar
              :name="comment.author ?? 'Someone'"
              :picture="getPicture(comment.authorId)"
              is-person
              :size="i === 0 ? 26 : 20"
            />
            <strong class="truncate">{{ comment.author ?? 'Someone' }}</strong>
            <span v-if="comment.tokenName" class="tag"><Bot class="icon tiny" />{{ comment.tokenName }}</span>
            <span class="time" :title="formatDateTime(comment.createdAt)">{{ formatTimeAgo(comment.createdAt) }}</span>
            <span class="grow" />
            <button
              v-if="comment.authorId === me?.user?.userId"
              class="bare square delete"
              title="Delete"
              @click="remove(comment.id)"
            >
              <Trash2 class="icon small" />
            </button>
            <button
              v-if="i === 0"
              class="bare square"
              :title="comment.resolvedAt ? 'Reopen' : 'Mark as done'"
              @click="toggleResolved(comment)"
            >
              <RotateCcw v-if="comment.resolvedAt" class="icon small" />
              <CircleCheck v-else class="icon" />
            </button>
          </header>
          <div class="page" v-page-html="render(comment)" />
        </div>
        <form v-if="replyToId === firstComment.id" class="row" @submit.prevent="addReply(firstComment.id)">
          <input v-model="reply" v-focus class="input" placeholder="Reply" aria-label="Reply" />
          <button class="button primary" :disabled="isSending">Reply</button>
        </form>
        <button v-else class="reply" @click="replyToId = firstComment.id">Reply…</button>
      </article>
    </div>

    <form class="thread new" @submit.prevent="addComment">
      <textarea
        v-model="newComment"
        class="input"
        rows="3"
        placeholder="Comment on this page"
        aria-label="Comment"
        @keydown.ctrl.enter="addComment"
      />
      <div class="row end">
        <button class="button primary" :disabled="isSending || !newComment.trim()">Comment</button>
      </div>
    </form>
  </section>
</template>

<style scoped>
/* Stays visible while the page scrolls. The threads scroll separately, above the new comment. */
.comments {
  position: sticky;
  top: 4rem;
  display: flex;
  flex-direction: column;
  gap: 0.75rem;
  max-height: calc(100dvh - 5rem);
  animation: fade 0.2s ease-out;
}

.top { display: flex; align-items: center; gap: 0.75rem; }
.top h2 { font-size: 14px; font-weight: 600; }
.top label { font-size: 12px; color: var(--text-quiet); }
.empty { font-size: 13px; }

.threads {
  display: grid;
  align-content: start;
  gap: 0.75rem;
  min-height: 0;
  margin: 0 -0.35rem;
  padding: 0.15rem 0.35rem;
  overflow-y: auto;
}

.thread {
  display: grid;
  gap: 0.75rem;
  padding: 0.75rem 0.875rem;
  border: 1px solid var(--line);
  border-radius: 0.75rem;
  background: var(--paper);
  box-shadow: 0 1px 2px rgb(28 25 23 / 0.04);
  transition: border-color 0.15s, box-shadow 0.15s;
}

.dark .thread { background: var(--raised); }

.thread:hover {
  border-color: rgb(var(--ink) / 0.14);
  box-shadow: 0 1px 2px rgb(28 25 23 / 0.05), 0 6px 18px -10px rgb(28 25 23 / 0.18);
}

.thread:focus-within {
  border-color: color-mix(in oklab, var(--accent) 45%, transparent);
  box-shadow: 0 0 0 3px color-mix(in oklab, var(--accent) 12%, transparent);
}

.thread.resolved { background: var(--soft); opacity: 0.7; }
.comment + .comment { padding-top: 0.75rem; border-top: 1px solid var(--line); }

.comment header {
  display: flex;
  align-items: center;
  gap: 0.5rem;
  font-size: 13px;
}

.comment strong { font-weight: 600; }
.time { flex: none; font-size: 12px; color: var(--text-faint); }
.comment .bare { width: 1.5rem; height: 1.5rem; }
.delete { opacity: 0; }
.comment:hover .delete, .delete:focus-visible { opacity: 1; }
.page { margin: 0.35rem 0 0 2.1rem; font-size: 13px; line-height: 1.55; }

.reply {
  width: 100%;
  padding: 0.4rem 0.75rem;
  border-radius: 0.5rem;
  background: var(--hover);
  font-size: 13px;
  color: var(--text-quiet);
}

.new { flex: none; gap: 0.5rem; }

.new textarea {
  resize: vertical;
  border-color: transparent;
  background: none;
  padding: 0.25rem;
  box-shadow: none;
  font-size: 13px;
}
</style>
