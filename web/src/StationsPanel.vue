<script setup lang="ts">
import { numberFormat, periodLabel } from './format'
import { t } from './observer/locale'
import {computed,ref} from 'vue'
import type {ConflictEpisode, SecurityProfile} from './api'
import {formatMoney} from './money'
import FrontMonths from './FrontMonths.vue'
import WarSituation from './WarSituation.vue'
import CampaignStatus from './CampaignStatus.vue'
import { groupCampaigns, operationPhase } from './campaignReview'
import WarMandates from './WarMandates.vue'
import WarCoalitions from './WarCoalitions.vue'

export type StationFilters = {
  scope: 'region' | 'country' | 'world'
  status: 'open' | 'frozen' | 'past'
  phase?: string
  category: string
  basesOpen: boolean
  episode: string
}
const props=defineProps<{profile:SecurityProfile;territoryId:string;location:(id:string)=>string;restore?:StationFilters}>()
const emit=defineEmits<{inspect:[id:string,region:string,filters:StationFilters]}>()
const regional = computed(() => props.territoryId !== props.profile.countryId)
const scope = ref<StationFilters['scope']>(props.restore?.scope ?? (regional.value ? 'region' : 'country'))
const status = ref<StationFilters['status']>(props.restore?.status ?? 'open')
const phase = ref(props.restore?.phase ?? '')
const bases = ref<HTMLDetailsElement>()
const filter=ref(props.restore?.category ?? '')
function inspect(episode: string, id: string, region: string) {
  emit('inspect', id, region, { scope: scope.value, status: status.value, phase: phase.value, category: filter.value,
    basesOpen: !!bases.value?.open, episode })
}
const num = numberFormat({ maximumFractionDigits: 1 }).format
const usd=(n:number)=>formatMoney(n,'USD',1)
const pct=numberFormat({style:'percent', maximumFractionDigits:1}).format
function monthlyMaximum(date:string) {
  const start = new Date(date+'T00:00:00Z')
  const last = new Date(Date.UTC(start.getUTCFullYear(),start.getUTCMonth()+1,0)).getUTCDate()
  const elapsed = date.slice(0,7)===props.profile.date.slice(0,7) ? Number(props.profile.date.slice(8,10)) : last
  return 3 * elapsed
}
const burden=computed(()=>regional.value ? null : props.profile.burden)
const rows=computed(()=>(props.profile.stations??[]).filter(s=>!filter.value||s.branch===filter.value))
function inScope(e: ConflictEpisode) {
  if (scope.value === 'world') return true
  if (scope.value === 'region') return e.fronts.some(f => f.regionId === props.territoryId)
  const country = props.profile.countryId
  return e.partners?.some(p => p.countryId === country) || e.chronicle?.strategy?.members.some(m => m.country === country) || e.sideA === country || e.sideB === country || e.participants?.includes(country) || e.assistance?.some(a => a.countryId === country) || e.onNationalTerritory
}
const scopedEpisodes=computed(()=>(props.profile.episodes??[]).filter(e=>inScope(e) && (status.value === 'past'
  ? !!e.end : !e.end && (status.value === 'open' || e.chronicle?.phase === 'Frozen')))
  .map(e => scope.value === 'region' ? { ...e, fronts: e.fronts.filter(f => f.regionId === props.territoryId) } : e)
  .sort((a,b)=>(b.end??b.start??'').localeCompare(a.end??a.start??'')))
const options = computed(() => {
  const counts = new Map<string, number>()
  for (const e of scopedEpisodes.value) {
    const name = operationPhase(e)
    counts.set(name, (counts.get(name) ?? 0) + 1)
  }
  if (phase.value && !counts.has(phase.value)) counts.set(phase.value, 0)
  return [...counts].sort(([a],[b]) => t(a).localeCompare(t(b)))
})
// Keep summaries searchable. Large conflicts can have hundreds of reports.
// A single local front is the requested detail. Keep larger lists lazy.
const initial = props.restore?.episode ?? (scope.value === 'region' && scopedEpisodes.value.length === 1
  ? scopedEpisodes.value[0]?.id : undefined)
const expanded = ref(new Set(initial ? [initial] : []))
function toggleEpisode(id: string, event: Event) {
  if ((event.target as HTMLDetailsElement).open) expanded.value.add(id)
  else expanded.value.delete(id)
}
const episodes = computed(() => phase.value ? scopedEpisodes.value.filter(e => operationPhase(e) === phase.value) : scopedEpisodes.value)
const groups = computed(() => groupCampaigns(episodes.value))
</script>

<template>
  <section class="station-register" aria-label="Regional stationing and conflicts">
    <details v-if="profile.stations" ref="bases" :open="restore?.basesOpen">
      <summary><span>Regional bases</span> · {{ profile.stations.length }}</summary>
      <p class="note">Markers represent regional totals. Costs are included in existing spending.</p>
      <select v-model="filter" aria-label="Base category">
        <option value="">All services</option>
        <option value="Land">Ground forces</option>
        <option value="Air">Air force</option>
        <option value="Navy">Navy</option>
        <option value="Joint">Joint services</option>
      </select>
      <details v-for="s in rows" :key="s.id">
        <summary>{{ location(s.region) }} · {{ s.branch }} · {{ s.country }}</summary>
        <p>{{ s.status }} <strong>{{ s.host === s.country ? 'Domestic' : 'Foreign presence' }}</strong></p>
        <p v-if="s.shared">Shared civil use</p>
        <p>Permanent / temporary <b>{{ num(s.permanent) }} / {{ num(s.temporary) }}</b></p>
        <p>Capacity <b>{{ num(s.capacity) }}</b></p>
        <progress :max="s.capacity" :value="s.permanent+s.temporary" aria-label="Occupancy" />
        <p v-if="s.permanent+s.temporary>s.capacity">Temporary overflow</p>
        <p>Site condition <b>{{ pct(s.condition) }}</b></p>
        <p>Operations / construction <b>{{ usd(s.operationsUsd) }} / {{ usd(s.constructionUsd) }}</b></p>
        <p>Civilian jobs <b>{{ num(s.civilJobs) }}</b></p>
        <p>Local support <b>{{ num(s.publicSupport) }}%</b></p>
        <details>
          <summary>Staffing history</summary>
          <p v-for="h in s.history" :key="h.date">{{ h.date }} · {{ h.status }} <b>{{ num(h.personnel) }}</b></p>
        </details>
      </details>
      <details v-if="profile.postings?.length">
        <summary>Formation history</summary>
        <p v-for="p in profile.postings" :key="p.formation+p.since">{{ p.since }} · {{ p.formation }} <b>{{ location(p.region) }}</b></p>
      </details>
      <article v-for="a in profile.stationAgreements" :key="a.guest+a.region">
        <strong>{{ a.guest }} → {{ a.host }} · {{ location(a.region) }} · {{ a.basis }}</strong>
        <p class="note">Simulated posting under a treaty framework</p>
        <p>{{ a.from }} – {{ a.ended ?? a.until }} <b>{{ a.reason ?? 'In force' }}</b></p>
        <p>Monthly host payment <b>{{ usd(a.feeUsd) }}</b></p>
        <p>Host support <b>{{ num(a.support) }}%</b></p>
      </article>
    </details>
    <details :open="!!restore">
      <summary>
        <span>{{ scope === 'world' ? 'World conflicts' : 'Conflicts' }}</span>
        <span v-if="regional && scope === 'country'"> · {{ location(profile.countryId) }}</span> · {{ episodes.length }}
      </summary>
      <select v-model="scope" aria-label="Conflict scope" @change="phase = ''">
        <option v-if="regional" value="region">Selected region</option>
        <option value="country">Selected country</option>
        <option value="world">World conflicts</option>
      </select>
      <select v-model="status" aria-label="Conflict filter" @change="phase = ''">
        <option value="open">Open crises and conflicts</option>
        <option value="frozen">Frozen conflicts</option>
        <option value="past">Concluded episodes</option>
      </select>
      <select v-if="options.length > 1 || phase" v-model="phase" :aria-label="t('Conflict phase')">
        <option value="">{{ t('All conflict phases') }} · {{ scopedEpisodes.length }}</option>
        <option v-for="[name, count] in options" :key="name" :value="name">{{ t(name) }} · {{ count }}</option>
      </select>
      <p v-if="!episodes.length">No matching episodes.</p>
      <template v-for="group in groups" :key="group.key">
        <h4 v-if="group.rows.length > 1">{{ t('Common opponent') }} · {{ location(group.key) }} ({{ group.rows.length }})</h4>
        <details v-for="e in group.rows" :key="e.id" :open="expanded.has(e.id)" @toggle.self="toggleEpisode(e.id, $event)">
          <summary>{{ e.sideA }} · {{ e.domestic ? 'Domestic' : e.sideB }} · <span>{{ t(operationPhase(e)) }}</span></summary>
          <strong>{{ e.name }}</strong>
          <template v-if="expanded.has(e.id)">
            <WarSituation :episode="e" :location="location" />
            <CampaignStatus v-if="e.chronicle?.operation" :episode="e" :op="e.chronicle.operation" :location="location" />
            <WarCoalitions :episode="e" :location="location" />
            <p v-if="e.start">{{ e.underwayAtOpening ? 'War began' : 'Military action authorized' }} · {{ e.start }}</p>
            <p v-if="e.end">{{ e.chronicle?.firstContact || e.underwayAtOpening ? 'Peace agreement' : 'Closed without fighting' }} · {{ e.end }}</p>
            <template v-if="e.chronicle">
              <p v-if="scope === 'region'" class="note">Statistics cover the whole conflict.</p>
              <h4 v-if="e.end && (e.chronicle.firstContact || e.underwayAtOpening)">Postwar report</h4>
              <p v-if="e.chronicle.firstContact">First / last contact <b>{{ e.chronicle.firstContact }} / {{ e.chronicle.lastContact }}</b></p>
              <p v-else>No recorded combat days</p>
              <p v-if="!e.underwayAtOpening && e.chronicle.openingActions && e.chronicle.openingActions !== 'None'">
                First armed contact <b>{{ e.chronicle.openingActions.split(', ').map(t).join(' · ') }}</b>
              </p>
              <p>Days of fighting <b>{{ e.chronicle.days }}</b></p>
              <p>Regional days of fighting <b>{{ e.chronicle.frontDays }}</b></p>
              <p><span>Days without fighting</span> <b>{{ e.chronicle.quietDays }}</b></p>
              <p v-if="e.chronicle.seaContactDays"><span>Days in a shared sea sector</span> <b>{{ e.chronicle.seaContactDays }}</b></p>
              <p>Pauses / resumptions <b>{{ e.chronicle.pauses }} / {{ e.chronicle.resumptions }}</b></p>
              <FrontMonths v-if="e.chronicle.frontMonths?.length" :reports="e.chronicle.frontMonths" :location="location" />
              <WarMandates v-if="e.chronicle.strategy" :strategy="e.chronicle.strategy" :episode="e" :location="location" :money="usd" />
              <template v-else-if="e.terms">
                <h4>Campaign objectives</h4>
                <p v-for="[side, aim] in [[e.sideA, e.terms.sideA], [e.sideB, e.terms.sideB]] as const" :key="side">
                  {{ side }} · <span>{{ aim.goal }}</span> <span v-if="aim.region">· {{ location(aim.region) }}</span>
                  <b>{{ pct(aim.fulfilment) }}</b>
                </p>
                <p v-if="e.terms.payer && !e.end">Reparations under negotiation <b>{{ e.terms.payer }} · {{ usd(e.terms.reparationsUsd) }}</b></p>
              </template>
              <p>Negotiating rounds <b>{{ e.chronicle.rounds }}</b></p>
              <p>Consent A / B <b>{{ num(e.chronicle.consentA) }}% / {{ num(e.chronicle.consentB) }}%</b></p>
              <p>Unresolved grievances <b>{{ num(e.chronicle.grievance) }} / 100</b></p>
              <article v-for="f in e.chronicle.factions" :key="f.name">
                <strong>{{ f.name }}</strong>
                <p>Support / consent <b>{{ num(f.support) }}% / {{ num(f.consent) }}%</b></p>
              </article>
              <p>Service / civilian deaths <b>{{ num(e.chronicle.serviceDeaths) }} / {{ num(e.chronicle.civilDeaths) }}</b></p>
              <p>Injuries / displacements <b>{{ num(e.chronicle.injured) }} / {{ num(e.chronicle.displaced) }}</b></p>
              <p>Capital damage <b>{{ usd(e.chronicle.capitalLossUsd) }}</b></p>
              <p>Conflict costs <b>{{ usd(e.chronicle.costUsd) }}</b></p>
              <article v-if="e.chronicle.agreement">
                <strong>{{ e.chronicle.agreement.terms }}</strong>
                <p v-if="e.chronicle.agreement.observers">International observer mission</p>
                <p v-if="e.chronicle.agreement.guarantors?.length">Security guarantors
                  <b>{{ e.chronicle.agreement.guarantors.map(id => location(id)).join(', ') }}</b>
                </p>
                <p v-if="e.chronicle.agreement.bufferRegions?.length">Demilitarized zone
                  <b>{{ e.chronicle.agreement.bufferRegions.map(id => location(id)).join(', ') }} · {{ e.chronicle.agreement.demilitarizedUntil }}</b>
                </p>
                <p>Recognition <b>{{ num(e.chronicle.agreement.recognition) }}%</b></p>
                <p v-if="e.chronicle.agreement.payer">Reparations paid / agreed <b>{{ usd(e.chronicle.agreement.paidUsd) }} / {{ usd(e.chronicle.agreement.reparationsUsd) }}</b></p>
              </article>
              <details>
                <summary>Monthly intensity</summary>
                <p class="note">Daily peak intensity adds up to three points per recorded day.</p>
                <div class="bars" aria-hidden="true">
                  <i v-for="m in e.chronicle.timeline" :key="m.date" :title="m.date" :style="{height:(2+56*m.intensity/monthlyMaximum(m.date))+'px'}" />
                </div>
                <div class="scroll">
                  <p v-for="m in e.chronicle.timeline" :key="m.date">{{ periodLabel(m.date) }} · {{ m.phase }} <b>{{ m.intensity }} / {{ monthlyMaximum(m.date) }}</b></p>
                </div>
              </details>
            </template>
            <article v-for="f in e.fronts" :key="f.id">
              <button type="button" :data-battle="f.id" @click="inspect(e.id,f.id,f.regionId)">{{ location(f.regionId) }} · {{ f.status }}</button>
              <p v-if="f.localParties">{{ location(f.localParties.sideA) }} · {{ location(f.localParties.sideB) }}</p>
              <p v-if="f.openedOn">{{ f.openedOn }} <span v-if="f.closedOn">– {{ f.closedOn }}</span> · <span>Days of fighting</span> <b>{{ f.activeDays }}</b></p>
              <p v-if="f.outcome||f.pauseReason">{{ f.outcome ?? f.pauseReason }}</p>
            </article>
          </template>
        </details>
      </template>
    </details>
    <details v-if="burden || profile.sheltered != null || profile.fledAbroad != null">
      <summary>Social costs and reconstruction</summary>
      <strong>{{ location(territoryId) }}</strong>
      <p>Refugees abroad / hosted <b>{{ num(profile.fledAbroad??0) }} / {{ num(profile.sheltered??0) }}</b></p>
      <template v-if="burden">
        <p class="note">Missing and captive personnel are counted separately from medical recovery.</p>
        <p>Missing / captive <b>{{ num(burden.missing) }} / {{ num(burden.captive) }}</b></p>
        <p>Long-term disability <b>{{ num(burden.disabled) }}</b></p>
        <p>Indirect deaths <b>{{ num(burden.indirectDeaths) }}</b></p>
        <p>Trauma index <b>{{ pct(burden.trauma) }}</b></p>
        <p>Anti-war protests <b>{{ pct(burden.protests) }}</b></p>
        <p>Informal economy pressure <b>{{ pct(burden.informality) }}</b></p>
        <p>Reconstruction burden <b>{{ pct(burden.recovery) }}</b></p>
        <p>Debt attributed to conflicts <b>{{ usd(burden.emergencyDebtUsd) }}</b></p>
        <p>Net reconstruction aid <b>{{ usd(burden.aidUsd) }}</b></p>
        <p>Net reparations <b>{{ usd(burden.reparationsUsd) }}</b></p>
        <p>Net stationing payments <b>{{ usd(burden.hostFeesUsd) }}</b></p>
      </template>
      <p v-else-if="regional" class="note">National costs are in the country's military overview.</p>
    </details>
  </section>
</template>

<style scoped>
.station-register{margin:8px 0;font-variant-numeric:tabular-nums;overflow-wrap:anywhere}
details{border-bottom:1px solid var(--line);padding:9px 0}
summary{font-weight:600;cursor:pointer;line-height:1.55}
details details{margin-left:7px;font-size:.95em}
details details summary{color:var(--mint)}
p{display:flex;justify-content:space-between;gap:4px;flex-wrap:wrap;margin:7px 0}
select,progress{width:100%;margin-top:8px;accent-color:var(--mint)}
article{background:var(--raised);border-radius:8px;padding:8px;margin:8px 0}
.note{font-size:.87em;color:var(--muted)}
.bars{display:flex;gap:1px;align-items:end;height:64px}
.bars i{flex:1;background:var(--mint)}
.scroll{max-height:210px;overflow:auto}
</style>
