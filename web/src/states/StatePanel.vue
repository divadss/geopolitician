<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref, shallowRef, watch } from 'vue'
import {agenda} from './desk'
import { creditUnit, t } from '../observer/locale'
import { amount, dated, formName, place, routeName, tx } from './catalog'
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
import OfficeIcon from './OfficeIcon.vue'
import './state.css'
import './office.css'

const FoundingWizard = stateView(() => import('./FoundingWizard.vue'))
const CabinetSeats = stateView(() => import('./CabinetSeats.vue'))
const OfficeDesk = stateView(() => import('./OfficeDesk.vue'))
const GovernmentDesk = stateView(() => import('./GovernmentDesk.vue'))
const StateRelations = stateView(() => import('./StateRelations.vue'))
const props = defineProps<{
  world: string; initial: string; country: string; paused: boolean; today: string; revision: number; branch: string
  polity?: string; archive?: string; administrator?: boolean; signedIn: boolean
}>()
const emit = defineEmits<{ pending:[count:number]; close: []; updated: []; locate: [id: string]; map: [map: RecognitionMap]; login: []; credit: [amount: number] }>()
const dialog = ref<HTMLDialogElement>()
const careerMenu = ref<HTMLDetailsElement>()
function outsideCareer(event: Event) {
  const menu = careerMenu.value
  if (menu?.open && event.target instanceof Node && !menu.contains(event.target)) menu.open = false
}
function cancel() {
  const menu = careerMenu.value
  if (!menu?.open) return close()
  menu.open = false
  menu.querySelector('summary')?.focus()
}
const review = ref<'reports' | 'submit' | 'appeal'>()
function report() {
  if (!props.signedIn) { emit('login'); return }
  review.value = 'submit'
}
const record = shallowRef<State>()
const mine = shallowRef<Mine>()
const reserved = shallowRef<Claim>()
const queued = ref(false)
const known = computed(() => mine.value?.claim ?? reserved.value)
const player = computed(() => {
  const snapshot = mine.value
  if (!snapshot?.cabinet) return
  const { speed, phase, paused, branchId } = snapshot
  return { ...snapshot.cabinet, clock: { speed, phase, paused, branchId } }
})
const offices = ref(false)
const retiring = ref(false)
const appointment = computed(() => mine.value?.appointment)
const career = computed(() => mine.value?.career)
const inOffice = computed(() => !props.polity && !!(player.value || appointment.value))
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
const title = computed(() => props.polity ? 'State profile' : player.value?.state.status === 'Dissolved' ? 'State records' : player.value || appointment.value ? 'Government office' :
  known.value?.status === 'Preparing' ? 'Preparing independence' : 'My state')
const limited = computed(() => known.value && known.value.status !== 'Cancelled' && !player.value)
const inFlight = computed(() => working.value || sending.value)
function close() { if (!inFlight.value) dialog.value?.close() }
// A map visit is reversible. Keep the actual editor and its validated inputs
// mounted, but never let it poll or act on a different game or account.
const parked=ref(false)
watch(player,value=>{if(!props.polity)emit('pending',value?agenda(value).count:0)})
function leaveForMap(){
  if (inFlight.value) return
  parked.value = !!player.value && !props.polity
  if (timer) { clearTimeout(timer); timer = undefined }
  close()
}
function resume(){
  if(!parked.value)return false
  parked.value=false
  dialog.value?.showModal()
  void load()
  return true
}
defineExpose({resume})
function locate(id: string) { emit('locate', id); leaveForMap() }
function showMap() {
  if (!state.value) return
  const s = state.value
  emit('map', { name: s.name, stateId: s.id, reviewed: s.diplomacy.reviewed, positions: s.diplomacy.positions, basis: term })
  leaveForMap()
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
      if (result.career?.availableOn || result.appointment) reserved.value = undefined
      if (result.career?.seat !== career.value?.seat || result.career?.availableOn) retiring.value = false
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
  if (parked.value || props.archive || timer || document.hidden || (!props.polity && !player.value && !appointment.value && known.value?.status !== 'Preparing')) return
  timer = setTimeout(() => { timer = undefined; void load() }, 1500)
}
watch(() => props.revision, refreshSoon)
watch(() => props.paused, () => { if (!props.polity) void load() })
const midnight = setInterval(() => {
  if (career.value?.availableOn && !career.value.ready && !document.hidden) void load()
}, 30000)
// An opt-in background check while this dialog remains mounted.
let background: ReturnType<typeof setInterval> | undefined
function visibility() {
  clearInterval(background)
  if (props.archive) return
  if (!document.hidden) { void load(); return }
  if (!player.value || typeof Notification !== 'function' || Notification.permission !== 'granted') return
  const key = ['cabinet.visit', props.branch, player.value.state.id, player.value.office.leader.mandate, 'alerts'].join('.')
  try {
    if (localStorage.getItem(key) === 'yes') background = setInterval(() => { if (!pending) void load() }, 60000)
  } catch { /* Browser storage is optional. */ }
}
onMounted(() => {
  dialog.value?.showModal()
  document.addEventListener('visibilitychange', visibility)
  void load()
})
onUnmounted(() => {
  clearInterval(midnight)
  lifetime.abort()
  clearInterval(background)
  document.removeEventListener('visibilitychange', visibility)
  clearTimeout(timer)
})
async function retire() {
  if (!career.value || inFlight.value) return
  working.value = true
  error.value = ''
  try {
    const { branch, country, seat } = career.value
    await stateApi(props.world, 'retire', { branch, country, seat, request: crypto.randomUUID() }, undefined, () => { queued.value = true })
    retiring.value = false
    dismiss()
    afterOrder()
  } catch (reason) { error.value = problem(reason) }
  finally { working.value = queued.value = false }
}
async function submit(input: Decision, repeated = false) {
  if (working.value || !mine.value || !player.value) return
  const c = player.value
  const instruction = repeated && retry.value ? retry.value : {
    ...input, id: crypto.randomUUID(), branch: mine.value.branchId,
    seat: career.value?.role === 'executive' ? career.value.seat : undefined,
    stateId: c.state.id, mandate: c.office.leader.mandate,
  }
  retry.value = undefined
  working.value = true
  error.value = ''
  dismiss()
  try {
    const answer = await stateApi<Receipt>(props.world, 'orders', instruction, undefined, () => { queued.value = true })
    receipt.value = answer.action === 'assent' && instruction.target ? { ...answer, id: instruction.target } : answer
    afterOrder()
  } catch (reason) {
    error.value = problem(reason)
    if (!(reason instanceof ApiError) || reason.status >= 500) retry.value = instruction
    void load()
  } finally { working.value = queued.value = false }
}
function reservation(claim: Claim) {
  reserved.value = claim
  if (mine.value) mine.value = { ...mine.value, claim, credits: mine.value.credits - claim.order.credits }
  afterOrder()
}
</script>

<template>
  <dialog
    ref="dialog" class="state-panel" :class="{ 'government-window': inOffice }" aria-labelledby="state-panel-title" @keydown.stop @cancel.prevent="cancel"
    @focusin="outsideCareer" @pointerdown="outsideCareer"
    @close="!parked && emit('close')"
  >
    <header role="none" class="state-heading">
      <h2 id="state-panel-title"><OfficeIcon v-if="inOffice" name="office" />{{ title }}</h2>
      <time v-if="record || mine"><OfficeIcon v-if="inOffice" name="calendar" />{{ dated(record?.date ?? (limited || inOffice ? mine?.date : today)) }}</time>
      <span v-if="mine"><OfficeIcon v-if="inOffice" name="coins" />{{ amount(mine.credits) }} {{ creditUnit(mine.credits) }}</span>
      <details v-if="(player || appointment) && career && !polity && !retiring" ref="careerMenu" class="career-tools">
        <summary :aria-label="tx('Manage career','Správa kariéry')" :title="tx('Manage career','Správa kariéry')">
          <span>{{ tx('Career','Kariéra') }}</span><OfficeIcon name="chevron" />
        </summary>
        <button type="button" class="state-text career-exit" :disabled="inFlight" @click="retiring=true">
          <OfficeIcon name="exit" />{{ tx('End career','Ukončit kariéru') }}
        </button>
      </details>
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
    <p v-if="queued" class="state-note" role="status">{{ tx('Order saved. Waiting for the new day.', 'Pokyn je uložený a čeká na začátek dalšího dne.') }}</p>
    <div v-if="refreshError || error" class="state-error" role="alert">
      {{ explain(refreshError || error) }}
      <button v-if="retry" type="button" @click="submit(retry, true)">Retry instruction</button>
      <button v-if="refreshError" type="button" @click="load">Refresh</button>
      <button v-else type="button" @click="error = ''">Dismiss</button>
    </div>
    <div v-else-if="message" class="state-note state-row" role="status">
      {{ message }} <button type="button" class="state-text" @click="dismiss">Dismiss</button>
    </div>
    <div v-if="retiring && (player || appointment) && career && !polity" class="state-note state-row">
      <span>{{ tx('Leave permanently? No refund. You can play again after midnight in Prague.', 'Opravdu odejít? Kredity se nevrací. Novou kariéru můžete začít po pražské půlnoci.') }}</span>
      <button type="button" :disabled="inFlight" @click="retiring = false">{{ t('Cancel') }}</button>
      <button type="button" :disabled="inFlight" @click="retire">{{ tx('Confirm departure', 'Potvrdit odchod') }}</button>
    </div>
    <div v-if="polity && record" class="state-scroll">
      <StateRelations :state="record" :archive="!!archive" @locate="locate" @map="showMap" @report="report" />
    </div>
    <GovernmentDesk
      v-else-if="player" :world="world" :cabinet="player" :busy="working" @submit="submit" @locate="locate"
      @map="showMap"
    />
    <OfficeDesk
      v-else-if="appointment && mine && career" :key="career.seat" :office="appointment" :career="career" :world="world" :today="mine.date"
      @working="working = $event" @updated="afterOrder" @refresh="load" @locate="locate"
    />
    <template v-else-if="career?.availableOn && !career.ready">
      <div class="state-note">
        <b>{{ tx('Your career has ended', 'Vaše kariéra skončila') }}</b> · {{ term(career.reason) }}
        <p>{{ tx('You can found a state or take office from', 'Založení státu i nástup do funkce se odemknou') }}
          <b>{{ dated(career.availableOn) }}</b> {{ tx('at midnight in Prague.', 'o půlnoci pražského času.') }}</p>
        <small>{{ tx('You can compare offices now. Your remaining credits stay on your account.', 'Funkce a ceny si můžete prohlédnout už teď. Zbývající kredity zůstávají na účtu.') }}</small>
      </div>
      <CabinetSeats v-if="mine?.available" :world="world" :mine="mine" :country="country" :paused="paused" @refresh="load" />
    </template>
    <p v-else-if="career && !career.availableOn && career.branch !== branch" class="state-empty">
      {{ tx('Active career in another world', 'Aktivní kariéra v jiném světě') }} · {{ career.scenario }} · {{ place(career.country) }}
    </p>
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
      <p v-else>{{ tx('Your career is active in another world.', 'Vaše kariéra je aktivní v jiném světě.') }}</p>
      <FoundingHistory v-if="known.status === 'Preparing' && mine?.story" :story="mine.story" preparing />
      <button v-if="known.status === 'Preparing'" type="button" @click="locate(known.order.draft.region)">Show on map</button>
    </div>
    <template v-else-if="mine?.available">
      <nav class="state-tabs" :aria-label="tx('Career', 'Kariéra')">
        <button type="button" :disabled="inFlight" :aria-pressed="!offices" @click="offices = false">{{ tx('Found a state', 'Založit stát') }}</button>
        <button type="button" :disabled="inFlight" :aria-pressed="offices" @click="offices = true">{{ tx('Take office', 'Převzít vládu nebo funkci') }}</button>
      </nav>
      <div v-if="known?.status === 'Cancelled'" class="state-note">{{ explain(known.reason) }} {{ 'The reservation was released.' }}</div>
      <CabinetSeats
        v-if="offices" :world="world" :mine="mine" :country="country" :paused="paused"
        @working="working = $event" @updated="afterOrder" @refresh="load"
      />
      <FoundingWizard
        v-else
        :world="world" :initial="initial" :country="country" :mine="mine" :paused="paused" :today="today"
        @reserved="reservation" @dirty="sending = $event" @refresh="load"
      />
    </template>
    <p v-else-if="!refreshError" class="state-empty">{{ mine ? 'Founding is unavailable in this world.' : 'Loading data…' }}</p>
  </dialog>
</template>
