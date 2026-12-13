<script setup lang="ts">
import { onMounted, onUnmounted, ref, shallowRef } from 'vue'
import { accountSession, signOut } from './api'
import type { AccountSession } from './api'
import AccountDirectory from './AccountDirectory.vue'
import { creditUnit, t } from './observer/locale'

const emit = defineEmits<{ administrator: [allowed: boolean]; balance: [value: number | null] }>()
const session = shallowRef<AccountSession>()
const dialog = ref<HTMLDialogElement>()
const directoryOpen = ref(false)
const signingOut = ref(false)
const sessionError = ref('')
const loginFailed = new URLSearchParams(location.search).get('signIn') === 'failed'
const numbers = new Intl.NumberFormat('en')
let refreshTimer: ReturnType<typeof setTimeout> | undefined
let refreshing = false
let stopped = false

async function refreshSession() {
  if (refreshing || signingOut.value || document.hidden) return
  refreshing = true
  clearTimeout(refreshTimer)
  try {
    const current = await accountSession()
    if (stopped) return
    session.value = current
    emit('balance', current.account?.credits ?? null)
    sessionError.value = ''
    emit('administrator', current.isAdministrator)
    if (!current.isAdministrator) directoryOpen.value = false
    if (current.account) {
      const delay = Math.max(1000, Date.parse(current.nextCreditAt) - Date.parse(current.observedAt) + 500)
      refreshTimer = setTimeout(() => { void refreshSession() }, delay)
    }
  } catch {
    if (stopped) return
    directoryOpen.value = false
    session.value = undefined
    emit('balance', null)
    sessionError.value = 'The account service could not be reached.'
    emit('administrator', false)
    refreshTimer = setTimeout(() => { void refreshSession() }, 15_000)
  } finally {
    refreshing = false
  }
}

function open() {
  dialog.value?.showModal()
  void refreshSession()
}

function accessLost() {
  directoryOpen.value = false
  session.value = undefined
  emit('administrator', false)
  emit('balance', null)
  void refreshSession()
}

defineExpose({ refreshSession })

async function logout() {
  signingOut.value = true
  sessionError.value = ''
  try {
    await signOut()
    emit('balance', null)
    emit('administrator', false)
    location.assign('/')
  } catch {
    sessionError.value = 'Sign-out failed. Try opening the account panel again.'
    signingOut.value = false
  }
}

onMounted(() => {
  document.addEventListener('visibilitychange', refreshSession)
  if (loginFailed) open()
  else void refreshSession()
})

onUnmounted(() => {
  stopped = true
  clearTimeout(refreshTimer)
  document.removeEventListener('visibilitychange', refreshSession)
})
</script>

<template>
  <button type="button" class="account-trigger" :aria-label="t(session?.account ? 'Account and credits' : 'Sign in')" @click="open">
    {{ session?.account ? numbers.format(session.account.credits) + ' ' + creditUnit(session.account.credits) : 'Sign in' }}
  </button>
  <dialog
    ref="dialog" class="account-dialog" :class="{ 'directory-open': directoryOpen }" aria-labelledby="account-title"
    @close="directoryOpen = false" @keydown.stop
  >
    <header>
      <h2 id="account-title">{{ directoryOpen ? 'Manage accounts' : session?.account ? 'Account' : 'Sign in' }}</h2>
      <form method="dialog"><button type="submit" aria-label="Close account panel">×</button></form>
    </header>
    <p v-if="sessionError || (loginFailed && !session?.account)" role="alert">
      {{ sessionError || 'Sign-in did not complete. Please try again.' }}
    </p>
    <AccountDirectory
      v-if="directoryOpen && session?.isAdministrator" :key="session.account?.id"
      @back="directoryOpen = false" @unauthorized="accessLost"
    />
    <template v-else-if="session?.account">
      <div class="account-balance"><strong>{{ numbers.format(session.account.credits) }}</strong> {{ creditUnit(session.account.credits) }}</div>
      <p class="account-caption">Earn {{ session.dailyCredits }} credits each day you visit while signed in. Day resets at midnight in {{ session.creditTimeZone }}.</p>
      <dl class="account-profile">
        <div><dt>Account</dt><dd>{{ session.account.name }}</dd></div>
        <div><dt>Sign-in provider</dt><dd>{{ session.account.provider }}</dd></div>
        <div><dt>Provider account ID</dt><dd><code>{{ session.account.providerSubject }}</code></dd></div>
      </dl>
      <div class="account-actions">
        <button v-if="session.isAdministrator" type="button" @click="directoryOpen = true">Manage accounts</button>
        <button type="button" :disabled="signingOut" @click="logout">Sign out</button>
      </div>
    </template>
    <ul v-else-if="session?.providers.length" class="sign-in-options">
      <li v-for="provider in session.providers" :key="provider.id">
        <a :href="'/api/v1/session/sign-in/' + encodeURIComponent(provider.id)">Continue with {{ provider.name }}</a>
      </li>
    </ul>
    <p v-else-if="session">The server has no sign-in providers configured.</p>
    <p v-else-if="!sessionError" role="status">Loading sign-in options…</p>
  </dialog>
</template>
