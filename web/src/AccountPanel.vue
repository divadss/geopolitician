<script setup lang="ts">
import { onMounted, onUnmounted, ref, shallowRef } from 'vue'
import { accountSession, listAccounts, signOut } from './api'
import type { AccountSession, AccountsPage } from './api'

const emit = defineEmits<{ administrator: [allowed: boolean]; balance: [value: number | null] }>()
const session = shallowRef<AccountSession>()
const page = shallowRef<AccountsPage>()
const offset = ref(0)
const priorOffsets: number[] = []
const dialog = ref<HTMLDialogElement>()
const directoryOpen = ref(false)
const loading = ref(false)
const signingOut = ref(false)
const sessionError = ref('')
const directoryError = ref('')
const loginFailed = new URLSearchParams(location.search).get('signIn') === 'failed'
const numbers = new Intl.NumberFormat('en')
const signedInAt = new Intl.DateTimeFormat('en-GB', { dateStyle: 'medium', timeStyle: 'short' })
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
    if (!current.isAdministrator) {
      directoryOpen.value = false
      page.value = undefined
    }
    if (current.account) {
      const delay = Math.max(1000, Date.parse(current.nextCreditAt) - Date.parse(current.observedAt) + 500)
      refreshTimer = setTimeout(() => { void refreshSession() }, delay)
    }
  } catch {
    if (stopped) return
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

async function loadAccounts(start: number, direction: 'first' | 'next' | 'previous') {
  if (loading.value || !session.value?.isAdministrator) return
  loading.value = true
  directoryError.value = ''
  try {
    const result = await listAccounts(start)
    if (!session.value?.isAdministrator) return
    if (direction === 'first') priorOffsets.length = 0
    else if (direction === 'next') priorOffsets.push(offset.value)
    else priorOffsets.pop()
    offset.value = start
    page.value = result
  } catch {
    directoryError.value = 'The account list could not be loaded.'
  } finally {
    loading.value = false
  }
}

function showDirectory() {
  directoryOpen.value = true
  void loadAccounts(0, 'first')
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
  <button type="button" class="account-trigger" :aria-label="session?.account ? 'Account and credits' : 'Sign in'" @click="open">
    {{ session?.account ? numbers.format(session.account.credits) + ' credits' : 'Sign in' }}
  </button>
  <dialog ref="dialog" class="account-dialog" aria-labelledby="account-title">
    <header>
      <h2 id="account-title">{{ session?.account ? 'Account' : 'Sign in' }}</h2>
      <form method="dialog"><button type="submit" aria-label="Close account panel">×</button></form>
    </header>
    <p v-if="sessionError || (loginFailed && !session?.account)" role="alert">
      {{ sessionError || 'Sign-in did not complete. Please try again.' }}
    </p>
    <template v-if="session?.account">
      <div class="account-balance"><strong>{{ numbers.format(session.account.credits) }}</strong> credits</div>
      <p class="account-caption">Earn {{ session.dailyCredits }} credits each day you visit while signed in. Day resets at midnight in {{ session.creditTimeZone }}.</p>
      <dl class="account-profile">
        <div><dt>Account</dt><dd>{{ session.account.name }}</dd></div>
        <div><dt>Sign-in provider</dt><dd>{{ session.account.provider }}</dd></div>
        <div><dt>Provider account ID</dt><dd><code>{{ session.account.providerSubject }}</code></dd></div>
      </dl>
      <div class="account-actions">
        <button v-if="session.isAdministrator" type="button" @click="showDirectory">Manage accounts</button>
        <button type="button" :disabled="signingOut" @click="logout">Sign out</button>
      </div>
      <section v-if="session.isAdministrator && directoryOpen" aria-labelledby="account-directory-title" class="account-directory">
        <h3 id="account-directory-title">Accounts and credits</h3>
        <p v-if="directoryError" role="alert">{{ directoryError }}</p>
        <p v-else-if="loading && !page" role="status">Loading accounts…</p>
        <template v-if="page">
          <div class="account-table">
            <table>
              <thead><tr><th scope="col">Account</th><th scope="col">Provider</th><th scope="col">Credits</th><th scope="col">Last sign-in</th></tr></thead>
              <tbody>
                <tr v-for="account in page.accounts" :key="account.id">
                  <th scope="row">{{ account.name }} <small>{{ account.id }}</small></th>
                  <td>{{ account.provider }}</td>
                  <td>{{ numbers.format(account.credits) }}</td>
                  <td><time :datetime="account.lastSignInAt">{{ signedInAt.format(new Date(account.lastSignInAt)) }}</time></td>
                </tr>
              </tbody>
            </table>
          </div>
          <div v-if="offset || page.nextOffset != null" class="account-actions">
            <button type="button" :disabled="loading || !offset" @click="loadAccounts(priorOffsets.at(-1) ?? 0, 'previous')">Previous</button>
            <button type="button" :disabled="loading || page.nextOffset == null" @click="loadAccounts(page.nextOffset ?? 0, 'next')">Next</button>
          </div>
        </template>
      </section>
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
