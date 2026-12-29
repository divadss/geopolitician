<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref, shallowRef, watch } from 'vue'
import { creditUnit, t } from '../observer/locale'
import { amount, dated, formName, place, routeName } from './catalog'
import { orderStatus, term } from './actions'
import { explain } from './messages'
import { stateApi, problem, type State, type Mine, type Decision, type Claim, type Instruction,
  type Response as Receipt } from './model'
import { ApiError } from '../api'
import type { RecognitionMap } from './recognition'
import FoundingHistory from './FoundingHistory.vue'
import { stateView } from './views'
import StateFlag from './StateFlag.vue'
import StateReports from './StateReports.vue'
import './state.css'

const FoundingWizard = stateView(() => import('./FoundingWizard.vue'))
const GovernmentDesk = stateView(() => import('./GovernmentDesk.vue'))
const StateRelations = stateView(() => import('./StateRelations.vue'))
const props = defineProps<{
  world: string; initial: string; country: string; paused: boolean; today: string; revision: number; branch: string
  polity?: string; archive?: string; administrator?: boolean; signedIn: boolean
}>()
const emit = defineEmits<{ close: []; updated: []; locate: [id: string]; map: [map: RecognitionMap]; login: []; credit: [amount: number] }>()
const dialog = ref<HTMLDialogElement>()
const review = ref<'reports' | 'submit' | 'appeal'>()
function report() {
  if (!props.signedIn) { emit('login'); return }
  review.value = 'submit'
}
const record = shallowRef<State>()
const mine = shallowRef<Mine>()
const reserved = shallowRef<Claim>()
const known = computed(() => mine.value?.claim ?? reserved.value)
const player = computed(() => mine.value?.cabinet)
const state = computed(() => record.value ?? player.value?.state)
const refreshError = ref('')
const error = ref('')
const mandateChanged = ref(false)
const receipt = shallowRef<Receipt>()
const message = computed(() => mandateChanged.value ? t('Your mandate has changed. Review your current powers.') :
  receipt.value && player.value ? orderStatus(player.value, receipt.value) : '')
function dismiss() {
  mandateChanged.value = false
  receipt.value = undefined
}
const working = ref(false)
const sending = ref(false)
const retry = shallowRef<Instruction>()
const lifetime = new AbortController()
let timer: ReturnType<typeof setTimeout> | undefined
let pending = false
let refreshAfter = false
const title = computed(() => props.polity ? 'State profile' : player.value?.state.status === 'Dissolved' ? 'State records' : player.value ? 'Government office' :
  known.value?.status === 'Preparing' ? 'Preparing independence' : 'My state')
const limited = computed(() => known.value && known.value.status !== 'Cancelled' && !player.value)
const inFlight = computed(() => working.value || sending.value)
function close() { if (!inFlight.value) dialog.value?.close() }
function locate(id: string) { emit('locate', id); close() }
function showMap() {
  if (!state.value) return
  const s = state.value
  emit('map', { name: s.name, stateId: s.id, reviewed: s.diplomacy.reviewed, positions: s.diplomacy.positions, basis: term })
  close()
}
function afterOrder() {
  emit('updated')
  void load()
}
async function load() {
  if (pending) { refreshAfter = true; return }
  if (lifetime.signal.aborted) return
  pending = true
  clearTimeout(timer)
  timer = undefined
  try {
    if (props.polity) {
      const suffix = props.archive ? '?date=' + encodeURIComponent(props.archive) : ''
      record.value = await stateApi<State>(props.world, 'public/' + encodeURIComponent(props.polity) + suffix, undefined, lifetime.signal)
    } else {
      const result = await stateApi<Mine>(props.world, 'mine', undefined, lifetime.signal)
      if (lifetime.signal.aborted) return
      if (result.branchId !== props.branch) { close(); return }
      if (mine.value?.cabinet && mine.value.cabinet.office.leader.mandate !== result.cabinet?.office.leader.mandate) {
        mandateChanged.value = true
        receipt.value = undefined
        retry.value = undefined
      }
      mine.value = result
      emit('credit', result.credits)
    }
    refreshError.value = ''
  } catch (reason) {
    if (!lifetime.signal.aborted) {
      refreshError.value = problem(reason)
      if (reason instanceof ApiError && [401,403].includes(reason.status)) mine.value = undefined
    }
  } finally {
    pending = false
    if (refreshAfter) { refreshAfter = false; void load() }
  }
}
function refreshSoon() {
  if (props.archive || timer || document.hidden || (!props.polity && !player.value && known.value?.status !== 'Preparing')) return
  timer = setTimeout(() => { timer = undefined; void load() }, 1500)
}
watch(() => props.revision, refreshSoon)
function visibility() { if (!document.hidden && !props.archive) void load() }
onMounted(() => {
  dialog.value?.showModal()
  document.addEventListener('visibilitychange', visibility)
  void load()
})
onUnmounted(() => {
  lifetime.abort()
  document.removeEventListener('visibilitychange', visibility)
  clearTimeout(timer)
})
async function submit(input: Decision, repeated = false) {
  if (working.value || !mine.value || !player.value) return
  const c = player.value
  const instruction = repeated && retry.value ? retry.value : {
    ...input, id: crypto.randomUUID(), branch: mine.value.branchId,
    stateId: c.state.id, mandate: c.office.leader.mandate,
  }
  retry.value = undefined
  working.value = true
  error.value = ''
  dismiss()
  try {
    const answer = await stateApi<Receipt>(props.world, 'orders', instruction)
    receipt.value = answer.action === 'assent' && instruction.target ? { ...answer, id: instruction.target } : answer
    afterOrder()
  } catch (reason) {
    error.value = problem(reason)
    if (!(reason instanceof ApiError) || reason.status >= 500) retry.value = instruction
    void load()
  } finally { working.value = false }
}
function reservation(claim: Claim) {
  reserved.value = claim
  if (mine.value) mine.value = { ...mine.value, claim, credits: mine.value.credits - claim.order.credits }
  afterOrder()
}
</script>

<template>
  <dialog
    ref="dialog" class="state-panel" aria-labelledby="state-panel-title" @keydown.stop @cancel.prevent="close"
    @close="emit('close')"
  >
    <header class="state-heading">
      <h2 id="state-panel-title">{{ title }}</h2>
      <time v-if="record || mine">{{ dated(record?.date ?? (limited || player ? mine?.date : today)) }}</time>
      <span v-if="mine">{{ amount(mine.credits) }} {{ creditUnit(mine.credits) }}</span>
      <button
        v-if="administrator && !archive && !polity" type="button" class="state-queue"
        aria-label="Reported identities" title="Reported identities" :disabled="inFlight" @click="review = 'reports'"
      >
        <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" width="18" height="18" aria-hidden="true">
          <path d="M12 2L21 5V11Q21 17 12 22Q3 17 3 11V5ZM12 7V13M12 15V17" />
        </svg>
      </button>
      <button v-if="!archive" type="button" class="state-reload" aria-label="Refresh" title="Refresh" :disabled="inFlight" @click="load">
        <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" width="18" height="18" aria-hidden="true">
          <path d="M20 5V11H14M20 11A8 8 0 1 0 19 16" />
        </svg>
      </button>
      <button type="button" class="state-close" aria-label="Close" :disabled="inFlight" @click="close">×</button>
    </header>
    <StateReports
      v-if="review && (review !== 'reports' || administrator)" :world="world" :branch="branch" :state="state" :mode="review"
      @close="review = undefined" @updated="afterOrder"
    />
    <div v-if="player && (player.state.flagHidden || player.state.nameHidden)" class="state-note state-row">
      A neutral name or flag is in use.
      <button type="button" class="state-text" @click="review = 'appeal'">Request a review</button>
    </div>
    <div v-if="refreshError || error" class="state-error" role="alert">
      {{ explain(refreshError || error) }}
      <button v-if="retry" type="button" @click="submit(retry, true)">Retry instruction</button>
      <button v-if="refreshError" type="button" @click="load">Refresh</button>
      <button v-else type="button" @click="error = ''">Dismiss</button>
    </div>
    <div v-else-if="message" class="state-note state-row" role="status">
      {{ message }} <button type="button" class="state-text" @click="dismiss">Dismiss</button>
    </div>
    <div v-if="polity && record" class="state-scroll">
      <StateRelations :state="record" :archive="!!archive" @locate="locate" @map="showMap" @report="report" />
    </div>
    <GovernmentDesk
      v-else-if="player" :cabinet="player" :busy="working" @submit="submit" @locate="locate"
      @map="showMap"
    />
    <div v-else-if="limited && known" class="state-scroll">
      <div class="state-signature">
        <StateFlag :flag="known.order.draft.flag" />
        <div><h3 v-text="known.order.draft.name" />
          <small>{{ place(known.order.draft.region) }} · {{ routeName(known.order.draft.route) }} · {{ formName(known.order.draft.form) }}</small>
        </div>
      </div>
      <dl class="state-facts">
        <div><dt>Confirmed</dt><dd>{{ dated(known.confirmed) }}</dd></div>
        <div><dt>Effective date</dt><dd>{{ dated(known.effective) }}</dd></div>
        <div><dt>{{ known.status === 'Preparing' ? 'Reserved credits' : 'Credits spent' }}</dt><dd>{{ amount(known.order.credits) }}</dd></div>
      </dl>
      <p v-if="known.status === 'Preparing'">All decisions are signed. Independence proceeds when the game clock reaches the effective date, even if you are away.</p>
      <p v-else>The state belongs to another world or branch. This account has used its founding right.</p>
      <FoundingHistory v-if="known.status === 'Preparing' && mine?.story" :story="mine.story" preparing />
      <button v-if="known.status === 'Preparing'" type="button" @click="locate(known.order.draft.region)">Show on map</button>
    </div>
    <template v-else-if="mine?.available">
      <div v-if="known?.status === 'Cancelled'" class="state-note">{{ explain(known.reason) }} {{ 'The reservation was released.' }}</div>
      <FoundingWizard
        :world="world" :initial="initial" :country="country" :mine="mine" :paused="paused" :today="today"
        @reserved="reservation" @dirty="sending = $event" @refresh="load"
      />
    </template>
    <p v-else-if="!refreshError" class="state-empty">{{ mine ? 'Founding is unavailable in this world.' : 'Loading data…' }}</p>
  </dialog>
</template>
