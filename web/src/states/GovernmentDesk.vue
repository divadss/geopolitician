<script setup lang="ts">
import WarCouncil from './WarCouncil.vue'
import { computed, nextTick, onBeforeUnmount, onMounted, ref, shallowRef, watch } from 'vue'
import { request } from '../api'
import type { CabinetVisit } from './model'
import ReturnBrief from './ReturnBrief.vue'
import CabinetTimeline from './CabinetTimeline.vue'
import { registerCabinet } from './cabinetPush'
import { durationLabel } from '../format'
import { flagAsset } from '../map-assets'
import { displayCountry } from '../observer/preferences'
import { dated, decimal, place, role, tx } from './catalog'
import { term } from './actions'
import { explain } from './messages'
import { agenda, programme, sections, type Section } from './desk'
import type { Cabinet, Checkpoint, Decision } from './model'
import type { StatementReview } from './transfers'
import { stateView } from './views'
import OfficeIcon from './OfficeIcon.vue'
import StateFlag from './StateFlag.vue'
import GovernmentOverview from './GovernmentOverview.vue'
import GovernmentActions from './GovernmentActions.vue'
import GovernmentProgramme from './GovernmentProgramme.vue'
import GovernmentBudget from './GovernmentBudget.vue'
import GovernmentPolitics from './GovernmentPolitics.vue'
import ProductionPanel from "./ProductionPanel.vue"
import PublicAffairsPanel from './PublicAffairsPanel.vue'
import LanguagePolicy from './LanguagePolicy.vue'
import FaithPolicy from './FaithPolicy.vue'
import RuralPolicy from './RuralPolicy.vue'
import CommercePolicy from './CommercePolicy.vue'
import MaterialPolicy from './MaterialPolicy.vue'
import CivicPanel from './CivicPanel.vue'
import ConferencePanel from './ConferencePanel.vue'
import GovernmentSecurity from './GovernmentSecurity.vue'
import GovernmentRecord from './GovernmentRecord.vue'

const StandingOrders = stateView(() => import('./StandingOrders.vue'))
const StateRelations = stateView(() => import('./StateRelations.vue'))
const props = defineProps<{ cabinet: Cabinet; busy: boolean; world: string }>()
const emit = defineEmits<{ submit: [decision: Decision]; locate: [id: string]; map: [] }>()
const tab = ref<Section>('desk')
const risks=computed(()=>props.cabinet.briefing?.materials?.filter(m=>m.critical)??[])
const statement = shallowRef<StatementReview>()
const page = ref<HTMLElement>()
const requested = ref('')
const subject = ref('')
// A single draft survives a visit to another section of the same mandate.
// A specific shortcut, a new office or a new mandate starts a clean editor.
const editorVersion = ref(0)
const state = computed(() => props.cabinet.state)
const countryName = computed(() => props.cabinet.flagId && !state.value.nameHidden ?
  displayCountry({ id: state.value.id, name: state.value.name }) : state.value.name)
const dissolved = computed(() => state.value.status === 'Dissolved')
const tabs = computed(() => sections(dissolved.value))
const keepsHome = computed(() => !props.cabinet.frontier || props.cabinet.frontier.districts.some(d =>
  d.region === state.value.region && d.sovereign === state.value.id))
const currency = computed(() => props.cabinet.currency ?? state.value.monetary?.code ?? state.value.partition?.currency)
const leader = computed(() => props.cabinet.office.leader)
const active = computed(() => leader.value.status === 'office' && !dissolved.value)
const died = computed(() => leader.value.status === 'deceased' ? leader.value.dead ?? leader.value.since : null)
const inbox = computed(() => agenda(props.cabinet))
const visitKey = computed(() => ['cabinet.visit', props.cabinet.clock?.branchId, state.value.id, leader.value.mandate].join('.'))
const last = shallowRef<Checkpoint>()
const preferences = ref<CabinetVisit>({severity:1,digest:false,handled:[]})
const timeline = ref<InstanceType<typeof CabinetTimeline>>()
const focus = ref<{ page: string; id: string }>()
async function briefing(fields: { visit?: boolean; severity?: number; digest?: boolean; toggle?: string; status?:string; draft?:string }) {
  if (!props.cabinet.clock) return
  const key = visitKey.value
  try {
    const data = await request<CabinetVisit>('/' + encodeURIComponent(props.world) + '/states/briefing',{
      method:'POST', headers:{ 'Content-Type':'application/json' },keepalive:true,
      body:JSON.stringify({ branch:props.cabinet.clock.branchId,country:state.value.id,mandate:leader.value.mandate,...fields }),
    })
    if (visitKey.value !== key) return
    preferences.value = data

    if (fields.visit && data.last && data.last.on <= props.cabinet.today.on && (!last.value || last.value.on < data.last.on)) last.value = data.last
    return data
  } catch { if (!fields.visit) alertError.value = tx('Could not save your settings','Nastavení se nepodařilo uložit') }
}
function jump(page: string,id: string) {
  focus.value = { page,id }
  if (page === 'war') { decide('peace',id.slice(4)); return }
  if (page === 'meetings'||page==='petition') { navigate(page==='petition'?'politics':'diplomacy'); void nextTick(()=>document.getElementById(id)?.scrollIntoView({block:'center'})); return }
  if (page === 'desk') {
    document.getElementById(id)?.scrollIntoView({block:'center'})
    return
  }
  navigate(page === 'history' ? 'history' : 'standing')
}
const notifications = ref(false)
const background = ref(false)
const registering = ref(false)
const alertError = ref('')
const canNotify = typeof Notification === 'function'
watch(visitKey, id => {
  last.value = undefined
  preferences.value = {severity:1,digest:false,handled:[]}
  focus.value = undefined
  void briefing({ visit:true })
  try {
    const saved = JSON.parse(localStorage.getItem(id) ?? 'null') as Checkpoint | null
    if (saved && saved.on <= props.cabinet.today.on) last.value = saved
    const mode = localStorage.getItem(id + '.alerts')
    notifications.value = canNotify && Notification.permission === 'granted' && (mode === 'yes' || mode === 'push')
    background.value = mode === 'push'
    alertError.value = ''
  } catch { /* Optional local briefing. */ }
}, { immediate: true })
async function alerts() {
  if (registering.value) return
  const key = visitKey.value
  const cabinet = props.cabinet
  const enable = !notifications.value
  alertError.value = ''
  registering.value = true
  try {
    if (enable && await Notification.requestPermission() !== 'granted') {
      alertError.value = tx('Notifications are blocked in this browser.', 'Prohlížeč nepovolil oznámení.')
      return
    }
    let push = false
    if (enable || background.value) {
      try { push = await registerCabinet(props.world, cabinet, enable) }
      catch {
        if (!enable) {
          alertError.value = tx('Could not unsubscribe. Try again.', 'Odhlášení se nezdařilo. Zkuste to znovu.')
          return
        }
      }
    }
    if (key !== visitKey.value) return
    background.value = push
    notifications.value = enable
    localStorage.setItem(key + '.alerts', push ? 'push' : enable ? 'yes' : 'no')
  } finally { registering.value = false }
}
async function openNotice(id?:string) {
  navigate('desk')
  const target = id ?? (await briefing({}))?.notice
  await nextTick()
  const row = timeline.value?.first(target)
  if (row) jump(row.page,row.id)
  else if (target) alertError.value = tx('The original item is no longer open.', 'Původní záležitost už není otevřená.')
}
function handleNotice(e:MessageEvent) {
  if (e.data?.type==='cabinet-open') openNotice()
}
onMounted(() => {
  navigator.serviceWorker?.addEventListener('message',handleNotice)
  try {
    if (sessionStorage.getItem('open-cabinet-notice')) {
      sessionStorage.removeItem('open-cabinet-notice')
      openNotice()
    }
  } catch { /* Storage is optional. */ }
})
let lastDigest = ''
watch(() => inbox.value.count, (count, before) => {
  if (notifications.value && !background.value && count > before && document.hidden && Notification.permission === 'granted') {
    const date = new Date().toISOString().slice(0,10)
    if (preferences.value.digest && lastDigest === date) return
    const issue = timeline.value?.first()
    if ((issue?.level ?? 1) < preferences.value.severity) return
    try {
      const note = new Notification(countryName.value, { body: tx('Decisions awaiting you', 'Čeká na vaše rozhodnutí') + ' · ' + count, tag: visitKey.value })
      lastDigest = date
      note.onclick = () => { window.focus();void openNotice(issue?.id) }
    }
    catch { /* Notification delivery is optional. */ }
  }
})
onBeforeUnmount(() => {
  navigator.serviceWorker?.removeEventListener('message',handleNotice)
  if (active.value) {
    void briefing({ visit:true })
    try { localStorage.setItem(visitKey.value, JSON.stringify(props.cabinet.today)) } catch { /* No local storage. */ }
  }
})
const commitments = computed(() => programme(props.cabinet))
const treaty = computed(() => props.cabinet.powers.find(p => p.id === 'treaty'))
const pendingTreaty = computed(() => props.cabinet.office.agenda.find(m => m.action === 'treaty'))

function navigate(id: Section, action = '', target = '') {
  if (!tabs.value.some(t => t.id === id)) id = 'desk'
  tab.value = id
  void nextTick(()=>page.value?.previousElementSibling?.querySelector('[aria-current]')?.scrollIntoView({block:'nearest',inline:'nearest'}))
  if (id !== 'finance') statement.value = undefined
  if (action) {
    requested.value = action
    subject.value = target
    editorVersion.value++
  }
  if (id !== 'actions' || !action) void nextTick(() => page.value?.scrollTo(0, 0))
}
function review(statementToShow: StatementReview) {
  statement.value = statementToShow
  navigate('finance')
}
function decide(id: string, target?: string) {
  if (!props.busy && props.cabinet.powers.some(p => p.id === id)) navigate('actions', id, target)
}
watch([() => state.value.id, () => leader.value.mandate, () => leader.value.status, dissolved], () => {
  requested.value = ''
  subject.value = ''
  editorVersion.value++
  navigate('desk')
})
</script>

<template>
  <div class="state-main">
    <div class="state-office-banner" :class="{ 'long-country': countryName.length > 12 }">
      <div class="office-country">
        <svg v-if="cabinet.flagId && !state.flagHidden" viewBox="0 0 640 480" width="56" height="42" aria-hidden="true">
          <use :href="flagAsset(cabinet.flagId)" width="100%" height="100%" />
        </svg>
        <StateFlag v-else :flag="state.flag" />
        <div>
          <h3 :title="countryName" v-text="countryName" />
          <button
            type="button" class="state-text office-link"
            :aria-label="dissolved ? tx('Founding region', 'Zakládající region') + ' · ' + place(state.region) : tx('Show on map', 'Ukázat na mapě')"
            @click="emit('locate', dissolved ? state.region : state.id)"
          >
            <OfficeIcon name="pin" />
            <span v-if="dissolved">{{ 'Founding region' }} · {{ place(state.region) }}</span>
            <span v-else><template v-if="state.parent && keepsHome">{{ place(state.region) }} · </template>{{ 'Show on map' }}</span>
          </button>
        </div>
      </div>
      <div class="office-holder">
        <b :title="active ? role(cabinet.model) : term(leader.status)">{{ active ? role(cabinet.model) : term(leader.status) }}</b>
        <small>{{ cabinet.people.party ?? 'Independent (nonpartisan)' }} <span class="office-age">· {{ durationLabel(cabinet.age, 'year') }}</span></small>
      </div>
      <div v-if="dissolved" class="office-stat">
        <small>Dissolved on</small><b>{{ dated(state.dissolvedOn) }}</b>
      </div>
      <div v-else class="office-stat">
        <small>{{ tx('Approval', 'Podpora vlády') }}</small><b>{{ decimal(cabinet.today.approval) }} %</b>
        <meter min="0" max="100" :value="cabinet.today.approval" aria-hidden="true" />
      </div>
      <div v-if="died" class="office-stat"><small>Date of death</small><b>{{ dated(died) }}</b></div>
      <div v-else-if="!dissolved" class="office-stat office-capital">
        <small>Political capital</small><b>{{ decimal(leader.capital) }} / 100</b>
        <meter min="0" max="100" :value="leader.capital" aria-hidden="true" />
      </div>
    </div>
    <div class="state-office-content">
      <nav class="state-desk-tabs" aria-label="Government office" :class="{ 'office-archive': dissolved }">
        <button
          v-for="item in tabs" :key="item.id" type="button" :aria-current="tab === item.id ? 'page' : undefined"
          :aria-label="item.title + (item.id === 'desk' && inbox.count ? ' (' + inbox.count + ')' : '')"
          :data-section="item.id" :disabled="busy" @click="navigate(item.id)"
        >
          <OfficeIcon :name="item.id" />
          <span class="desk-wide" v-text="item.title" />
          <span class="desk-short" v-text="item.short" />
          <b v-if="item.id === 'desk' && inbox.count">{{ inbox.count }}</b>
        </button>
      </nav>
      <div ref="page" class="state-scroll office-page" role="region" :aria-label="tabs.find(t => t.id === tab)?.title" @scroll.passive="($event.currentTarget as HTMLElement).closest('.state-main')?.classList.toggle('scrolled',($event.currentTarget as HTMLElement).scrollTop>80)">
        <button v-if="tab==='desk' && active && risks.length" type="button" class="state-text state-negative" @click="navigate('programme')">
          {{ tx('Critical material supplies','Ohrožené dodávky surovin') }} · {{ risks.length }} →
        </button>
        <GovernmentOverview
          v-if="tab === 'desk'" :last="last" :cabinet="cabinet" :inbox="inbox" :commitments="commitments" :active="active"
          :dissolved="dissolved" :busy="busy" :currency="currency" @submit="emit('submit', $event)"
          @locate="emit('locate', $event)" @navigate="navigate" @decide="decide"
        >
          <template v-if="active" #reports>
            <ReturnBrief :cabinet="cabinet" :last="last" @decide="decide" @jump="jump" />
            <CabinetTimeline ref="timeline" :cabinet="cabinet" :since="last?.on ?? cabinet.office.checkpoint.on" :settings="preferences" @toggle="(toggle,status)=>briefing({toggle,status})" @jump="jump" @locate="emit('locate',$event)" />
          </template>
        </GovernmentOverview>
        <StandingOrders
          v-else-if="tab === 'standing'" :focus="focus" :cabinet="cabinet" :busy="busy" :active="active"
          @submit="emit('submit', $event)" @locate="emit('locate', $event)" @decide="decide"
        />
        <div v-if="tab === 'standing' && canNotify && active" class="standing-line">
          <label>{{ tx('Notify me about','Upozornění') }}
            <select :value="preferences.severity" @change="briefing({severity:Number(($event.target as HTMLSelectElement).value)})">
              <option :value="1">{{ tx('Everything','Vše') }}</option><option :value="2">{{ tx('Decisions','Rozhodnutí') }}</option><option :value="3">{{ tx('Urgent only','Pouze naléhavé') }}</option>
            </select>
          </label>
          <label><input type="checkbox" :checked="preferences.digest" @change="briefing({digest:!preferences.digest})">{{ tx('Daily digest', 'Denní souhrn') }}</label>
        </div>
        <button v-if="tab === 'standing' && canNotify && active" type="button" class="state-text" :aria-pressed="notifications" :disabled="registering" @click="alerts">
          {{ notifications ? tx('Disable notifications', 'Vypnout upozornění') : tx('Enable notifications on this device', 'Zapnout upozornění na tomto zařízení') }}
        </button>
        <small v-if="tab === 'standing' && (notifications || alertError)" role="status">{{ alertError ||
          (background ? tx('Also when the game is closed', 'I při zavřené hře') : tx('Only while this office is open', 'Pouze při otevřené kanceláři')) }}</small>
        <LanguagePolicy v-if="tab==='programme' && active && cabinet.briefing?.communities?.law" :brief="cabinet.briefing.communities" :busy="busy" @submit="emit('submit',$event)" />
        <FaithPolicy v-if="tab==='programme' && active && cabinet.briefing?.faith" :brief="cabinet.briefing.faith" :busy="busy" @submit="emit('submit',$event)" />
        <ProductionPanel v-if="tab==='programme' && active && cabinet.briefing" :cabinet="cabinet" :busy="busy" @submit="emit('submit',$event)" />
        <RuralPolicy v-if="tab==='programme' && active && cabinet.briefing?.rural" :cabinet="cabinet" :busy="busy" @submit="emit('submit',$event)" />
        <CommercePolicy
          v-if="tab==='programme' && active && cabinet.briefing?.commerce" :market="cabinet.briefing.commerce"
          :partners="cabinet.briefing.tradingPartners??[]" :busy="busy" @submit="emit('submit',$event)"
        />
        <MaterialPolicy v-if="tab==='programme' && active && cabinet.briefing?.materials?.length" :cabinet="cabinet" :busy="busy" @submit="emit('submit',$event)" />
        <PublicAffairsPanel v-if="(tab==='politics'||tab==='programme') && active && cabinet.briefing" :projects="tab==='programme'" :cabinet="cabinet" :busy="busy" @locate="emit('locate',$event)" @submit="emit('submit',$event)" />
        <CivicPanel v-if="tab==='politics' && active && cabinet.briefing" :cabinet="cabinet" :busy="busy" @decide="decide" @submit="emit('submit',$event)" />
        <ConferencePanel v-if="tab==='diplomacy' && active && cabinet.briefing" :cabinet="cabinet" :busy="busy" @submit="emit('submit',$event)" />
        <GovernmentPolitics v-if="tab === 'politics'" :cabinet="cabinet" :active="active" :died="died" @decide="decide" @submit="emit('submit',$event)" />
        <GovernmentProgramme
          v-else-if="tab === 'programme'" :cabinet="cabinet" :commitments="commitments" :currency="currency"
          @locate="emit('locate', $event)" @decide="decide"
        />
        <GovernmentBudget
          v-else-if="tab === 'finance'" :cabinet="cabinet" :currency="currency" :review="statement" @decide="decide"
        />
        <StateRelations
          v-else-if="tab === 'diplomacy'" :state="state" :office="cabinet.people" :frontier="cabinet.frontier" :sheets="cabinet.sheets"
          :settlements="cabinet.settlements" :opinions="cabinet.opinions" :authorised="active && !!treaty && !treaty.obstacle" :currency="currency"
          @locate="emit('locate', $event)" @map="emit('map')" @treaty="id => decide('treaty', id)"
        >
          <template v-if="active && treaty?.obstacle" #availability>
            <div class="state-note state-row">
              <template v-if="pendingTreaty">
                <span>
                  {{ tx('Treaty under review', 'Projednávaná smlouva') }} · {{ place(pendingTreaty.target) }} ·
                  {{ term(pendingTreaty.option) }} · {{ dated(pendingTreaty.review) }}
                </span>
                <button type="button" class="state-text office-link" @click="navigate('desk')">
                  {{ tx('View on desk', 'Zobrazit v přehledu') }}<OfficeIcon name="arrow" />
                </button>
              </template>
              <span v-else>{{ explain(treaty.obstacle) }}</span>
            </div>
          </template>
        </StateRelations>
        <section v-else-if="tab === 'council'">
          <WarCouncil v-if="active && cabinet.council" :council="cabinet.council" :powers="cabinet.powers" :busy="busy" @decide="decide" />
          <p v-else>{{ tx('No active military command is available to this office.', 'Úřad nemá přístup k aktivnímu vojenskému velení.') }}</p>
        </section>
        <GovernmentSecurity
          v-else-if="tab === 'intelligence'" :cabinet="cabinet" :active="active" :currency="currency" :busy="busy"
          @decide="decide" @submit="emit('submit', $event)" @locate="emit('locate', $event)"
        />
        <GovernmentRecord v-else-if="tab === 'history'" :cabinet="cabinet" :currency="currency" @review="review" />
        <KeepAlive :key="editorVersion">
          <GovernmentActions
            v-if="tab === 'actions'" :draft="preferences.draft" :cabinet="cabinet" :requested="requested || undefined" :partner="subject || undefined" :busy="busy"
            @save="draft=>briefing({draft})" @submit="emit('submit', $event)"
          />
        </KeepAlive>
      </div>
    </div>
  </div>
</template>
