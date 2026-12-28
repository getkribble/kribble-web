<script setup lang="ts">
import { Lock, Mail, User } from '@lucide/vue'
import { computed, reactive, ref } from 'vue'
import { useRoute } from 'vue-router'
import { api } from '../api'
import { getErrorMessage } from '../errors'
import { router } from '../router'
import { loadMe, me, organisationName } from '../session'
import OrganisationLogo from '../ui/OrganisationLogo.vue'

const SAMPLE_HEADINGS = [
  { number: '1', title: 'First five minutes', isInner: false },
  { number: '1.1', title: 'Who to call', isInner: true },
  { number: '1.2', title: 'What to write down', isInner: true },
  { number: '2', title: 'Finding the cause', isInner: false },
  { number: '3', title: 'Afterwards', isInner: false },
]

const route = useRoute()

const invite = computed(() => (typeof route.query.invite === 'string' ? route.query.invite : undefined))
const isRegistering = computed(() => me.value?.isNew || !!invite.value)
const explanation = computed(() => {
  if (me.value?.isNew) return 'Create the first account. It will be the administrator of this server.'
  if (isRegistering.value) return 'Create an account to get started.'
  return 'Sign in to continue.'
})

const form = reactive({ name: '', email: '', password: '' })
const errorMessage = ref('')

async function submit() {
  errorMessage.value = ''
  try {
    if (isRegistering.value) await api.register({ ...form, invite: invite.value })
    else await api.signIn(form)
    await loadMe()
    await router.push(getNextAddress())
  } catch (error) {
    errorMessage.value = getErrorMessage(error)
  }
}

/** The page to open after signing in. Ignores addresses of other sites, such as //evil.example. */
function getNextAddress() {
  const next = String(route.query.next ?? '/')
  const isOnThisServer = next.startsWith('/') && !next.startsWith('//')
  return isOnThisServer ? next : '/'
}
</script>

<template>
  <main class="sign-in">
    <section class="picture grain" aria-hidden="true">
      <p class="brand"><OrganisationLogo :size="30" />{{ organisationName }}</p>
      <div class="papers">
        <div class="paper under" />
        <div class="paper">
          <p class="meta">Version 7, saved 2h ago by Leo</p>
          <h2 class="title">Incident runbook</h2>
          <p class="subtitle">What to do when production is on fire</p>
          <div class="lines"><i /><i /><i /></div>
          <div class="callout"><i /></div>
          <p
            v-for="heading in SAMPLE_HEADINGS"
            :key="heading.number"
            class="heading"
            :class="{ inner: heading.isInner }"
          >
            <span>{{ heading.number }}</span>{{ heading.title }}
          </p>
        </div>
      </div>
      <span />
    </section>

    <section class="form">
      <form class="stack" @submit.prevent="submit">
        <div>
          <OrganisationLogo class="phone-logo" :size="44" />
          <h1 class="title">{{ isRegistering ? 'Create your account' : 'Welcome back' }}</h1>
          <p class="quiet">{{ explanation }}</p>
        </div>
        <p v-if="errorMessage" class="error" role="alert">{{ errorMessage }}</p>
        <label v-if="isRegistering" class="input-with-icon">
          <User class="icon" />
          <input
            v-model="form.name"
            class="input"
            required
            placeholder="Your name"
            aria-label="Your name"
            autocomplete="name"
          />
        </label>
        <label v-if="isRegistering || !me?.hasDirectory" class="input-with-icon">
          <Mail class="icon" />
          <input
            v-model="form.email"
            class="input"
            type="email"
            required
            placeholder="Email address"
            aria-label="Email address"
            autocomplete="username"
          />
        </label>
        <label v-else class="input-with-icon">
          <User class="icon" />
          <input
            v-model="form.email"
            class="input"
            required
            placeholder="Username or email address"
            aria-label="Username or email address"
            autocomplete="username"
            autocapitalize="none"
          />
        </label>
        <label class="input-with-icon">
          <Lock class="icon" />
          <input
            v-model="form.password"
            class="input"
            type="password"
            required
            placeholder="Password"
            aria-label="Password"
            :autocomplete="isRegistering ? 'new-password' : 'current-password'"
          />
        </label>
        <small v-if="isRegistering" class="quiet">At least 10 characters.</small>
        <button class="button accent">{{ isRegistering ? 'Create account' : 'Sign in' }}</button>
      </form>
    </section>
  </main>
</template>

<style scoped>
.sign-in { display: flex; min-height: 100dvh; }

.picture {
  display: flex;
  flex-direction: column;
  justify-content: space-between;
  width: 55%;
  padding: 2.5rem 3rem;
  border-right: 1px solid var(--line);
  background-color: var(--side);
  overflow: hidden;
}

.brand {
  display: flex;
  align-items: center;
  gap: 0.6rem;
  font: 600 22px var(--display);
  letter-spacing: -0.01em;
}

.papers {
  position: relative;
  width: 100%;
  max-width: 30rem;
  margin: 2.5rem auto;
}

.paper {
  position: relative;
  padding: 2rem 2.25rem 2.5rem;
  border-radius: 0.75rem;
  background: var(--paper);
  box-shadow: 0 1px 2px rgb(28 25 23 / 0.04), 0 12px 40px -12px rgb(28 25 23 / 0.15), 0 0 0 1px rgb(var(--ink) / 0.06);
}

.dark .paper { background: var(--raised); }

.paper.under {
  position: absolute;
  inset: 0;
  translate: 0.75rem 0.75rem;
  rotate: 1.5deg;
  opacity: 0.6;
}

.paper .meta {
  margin-bottom: 1.25rem;
  padding-bottom: 0.5rem;
  border-bottom: 1px solid var(--line);
  font-size: 11px;
}

.paper .title { font-size: 1.9rem; }
.paper .subtitle { font-size: 15px; }
.lines { display: grid; gap: 0.625rem; margin: 1.5rem 0; }

i {
  display: block;
  height: 7px;
  border-radius: 99px;
  background: rgb(var(--ink) / 0.08);
}

.lines i:nth-child(2) { width: 92%; }
.lines i:nth-child(3) { width: 64%; }

.callout {
  margin-bottom: 1.5rem;
  padding: 0.75rem 1rem;
  border-left: 2px solid var(--accent);
  border-radius: 0.375rem;
  background: color-mix(in srgb, var(--accent) 7%, transparent);
}

.callout i { width: 80%; background: color-mix(in srgb, var(--accent-text) 25%, transparent); }

.heading {
  font-size: 13px;
  font-weight: 500;
  line-height: 1.8;
  color: var(--text-soft);
}

.heading.inner { padding-left: 0.75rem; font-weight: 400; color: var(--text-quiet); }

.heading span {
  display: inline-block;
  width: 2.25rem;
  font: 11px var(--mono);
  color: var(--text-faint);
}

.form {
  display: grid;
  flex: 1;
  place-items: center;
  padding: 2.5rem 1.5rem;
}

form { width: 100%; max-width: 24rem; gap: 0.75rem; }
form .title { margin-bottom: 0.4rem; font-size: 2rem; }
form > div { margin-bottom: 1rem; }
.input-with-icon { position: relative; }

.input-with-icon .icon {
  position: absolute;
  left: 0.75rem;
  top: calc(50% - 0.5rem);
  opacity: 0.4;
}

.input-with-icon .input { padding: 0.65rem 0.75rem 0.65rem 2.5rem; }
form .button { padding: 0.65rem; font-size: 14px; font-weight: 600; }

.error {
  padding: 0.5rem 0.75rem;
  border-radius: 0.375rem;
  background: color-mix(in srgb, var(--danger) 10%, transparent);
  color: var(--danger);
}

.phone-logo { display: none; margin-bottom: 1.5rem; }

@media (max-width: 1000px) {
  .picture { display: none; }
  .phone-logo { display: inline-grid; }
}
</style>
