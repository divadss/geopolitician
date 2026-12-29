<script setup lang="ts">
import { numberFormat, dateFormat } from './format'
import { defineAsyncComponent, onMounted, onUnmounted, ref, shallowRef } from 'vue'
import { accountSession, signOut } from './api'
import type { AccountSession } from './api'
const BackendPanel = defineAsyncComponent(() => import('./BackendPanel.vue'))
const AccountDirectory = defineAsyncComponent(() => import('./AccountDirectory.vue'))
import { creditUnit, t } from './observer/locale'
const resetTime = dateFormat({ dateStyle: 'short', timeStyle: 'short' }, 'en')

const props = defineProps<{ world?:string; country?:string; archive?:boolean; revision?:number; scenarios?:{id:string; name:string}[] }>()
const Tools = defineAsyncComponent(() => import('./InterventionPanel.vue'))
const accountTool = ref<'mine'|'admin'>()
const emit = defineEmits<{ government: []; administrator: [allowed: boolean]; balance: [value: number | null] }>()
const session = shallowRef<AccountSession>()
const dialog = ref<HTMLDialogElement>()
const panel = ref<'directory' | 'performance' | null>(null)
const signingOut = ref(false)
const sessionError = ref('')
const loginFailed = new URLSearchParams(location.search).get('signIn') === 'failed'
const googleCallback = location.origin + '/signin-google'
const configureGoogle = './scripts/configure-google.ps1 -Origin ' + location.origin
const numbers = numberFormat()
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
    if (!current.isAdministrator) panel.value = null
    if (current.account) {
      const delay = Math.max(1000, Date.parse(current.nextCreditAt) - Date.parse(current.observedAt) + 500)
      refreshTimer = setTimeout(() => { void refreshSession() }, delay)
    }
  } catch {
    if (stopped) return
    panel.value = null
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
  panel.value = null
  session.value = undefined
  emit('administrator', false)
  emit('balance', null)
  void refreshSession()
}

defineExpose({ refreshSession, open })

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
  <button type="button" class="account-trigger" :aria-label="t(session?.account ? 'Account and credits' : 'Sign in')" :title="t(session?.account ? 'Account and credits' : 'Sign in')" @click="open">
    <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" aria-hidden="true"><circle cx="12" cy="7" r="4" /><path d="M4 22v-3a8 7 0 0 1 16 0v3" /></svg>
    {{ session?.account ? numbers.format(session.account.credits) + ' ' + creditUnit(session.account.credits) : 'Sign in' }}
  </button>
  <dialog
    ref="dialog" class="account-dialog" :class="{ 'directory-open': panel }" aria-labelledby="account-title"
    @close="panel = null; accountTool = undefined" @keydown.stop
  >
    <header>
      <h2 id="account-title">{{ panel === 'performance' ? 'Server performance' : panel === 'directory' ? 'Manage accounts' : session?.account ? 'Account' : 'Sign in' }}</h2>
      <form method="dialog"><button type="submit" aria-label="Close account panel">×</button></form>
    </header>
    <p v-if="sessionError || (loginFailed && !session?.account)" role="alert">
      {{ sessionError || 'Sign-in did not complete. Please try again.' }}
    </p>
    <BackendPanel v-if="panel === 'performance' && session?.isAdministrator" :revision="revision" :scenarios="scenarios" @back="panel = null" @unauthorized="accessLost" />
    <AccountDirectory
      v-else-if="panel === 'directory' && session?.isAdministrator" :key="session.account?.id"
      @credits-changed="id => { if (id === session?.account?.id) refreshSession() }"
      @back="panel = null" @unauthorized="accessLost"
    />
    <template v-else-if="session?.account">
      <div class="account-balance"><strong>{{ numbers.format(session.account.credits) }}</strong> {{ creditUnit(session.account.credits) }}</div>
      <p class="account-caption">Earn {{ session.dailyCredits }} credits each day you visit while signed in. Day resets at midnight in {{ session.creditTimeZone }}.</p>
      <p class="account-caption">Next credit reset · {{ resetTime.format(new Date(session.nextCreditAt)) }} · {{ t('Local time') }}</p>
      <dl class="account-profile">
        <div><dt>Account</dt><dd>{{ session.account.name }}</dd></div>
        <div><dt>Sign-in provider</dt><dd>{{ session.account.provider }}</dd></div>
      </dl>
      <details class="account-technical"><summary>Technical details</summary>
        <dl><div><dt>Provider account ID</dt><dd><code>{{ session.account.providerSubject }}</code></dd></div></dl>
      </details>
      <div class="account-actions">
        <button v-if="world==='world-2000' && !archive" @click="dialog?.close(); emit('government')">My state</button>
        <button v-if="world==='world-2000' && !archive" @click="accountTool='mine'">My spending</button>
        <button v-if="world==='world-2000' && !archive && session.isAdministrator && country" @click="accountTool='admin'">Intervention rules</button>
        <button v-if="session.isAdministrator" type="button" @click="panel = 'directory'">Manage accounts</button>
        <button v-if="session.isAdministrator" type="button" @click="panel = 'performance'">Server performance</button>
        <button type="button" :disabled="signingOut" @click="logout">Sign out</button>
      </div>
    </template>
    <ul v-else-if="session?.providers.length" class="sign-in-options">
      <li v-for="provider in session.providers" :key="provider.id">
        <a
          :href="'/api/v1/session/sign-in/' + encodeURIComponent(provider.id)"
          :class="{ 'google-sign-in': provider.id === 'Google' }"
        >
          <img v-if="provider.id === 'Google'" src="./google-g.png" width="20" height="20" alt="">
          <span>Continue with {{ provider.name }}</span>
        </a>
      </li>
    </ul>
    <div v-else-if="session?.localSignInSetup" class="sign-in-setup">
      <p>You can explore the world as a guest. To sign in with Google, complete this one-time setup.</p>
      <ol>
        <li>
          <a href="https://console.cloud.google.com/auth/clients" target="_blank" rel="noopener noreferrer">Create a Google OAuth client</a>
          <span>Choose Web application and add this authorized redirect URI.</span>
          <code>{{ googleCallback }}</code>
        </li>
        <li>
          Download the client JSON. In PowerShell, run this command from the project folder and select the file.
          <code>{{ configureGoogle }}</code>
        </li>
        <li>Restart the local server, reload the page and choose Continue with Google.</li>
      </ol>
    </div>
    <p v-else-if="session">Sign-in is unavailable. You can still explore the world as a guest.</p>
    <p v-else-if="!sessionError" role="status">Loading sign-in options…</p>
    <Tools
      v-if="accountTool && props.world==='world-2000' && !archive && session?.account && (accountTool==='mine'||session.isAdministrator)"
      :account-tool="accountTool" :world="props.world" :country="country ?? ''" :name="''" date="" :paused="false"
      :admin="session.isAdministrator" :balance="session.account.credits" @close="accountTool=undefined"
    />
  </dialog>
</template>
