<script setup lang="ts">
import {computed,ref} from 'vue'
import type {SecurityProfile} from './api'
import {prefs} from './observer/preferences'
import {formatMoney} from './money'

const props=defineProps<{profile:SecurityProfile;location:(id:string)=>string}>()
defineEmits<{inspect:[id:string,region:string]}>()
const scope=ref('open')
const filter=ref('')
const num=(n:number)=>n.toLocaleString(prefs.language,{maximumFractionDigits:1})
const usd=(n:number)=>formatMoney(n,'USD',1)
const pct=(n:number)=>num(n*100)+'%'
function monthlyMaximum(date:string) {
  const start = new Date(date+'T00:00:00Z')
  const last = new Date(Date.UTC(start.getUTCFullYear(),start.getUTCMonth()+1,0)).getUTCDate()
  const elapsed = date.slice(0,7)===props.profile.date.slice(0,7) ? Number(props.profile.date.slice(8,10)) : last
  return 3 * elapsed
}
const burden=computed(()=>props.profile.burden)
const rows=computed(()=>(props.profile.stations??[]).filter(s=>!filter.value||s.branch===filter.value))
const episodes=computed(()=>(props.profile.episodes??[]).filter(e=>scope.value==='local'?
  e.sideA===props.profile.countryId||e.sideB===props.profile.countryId||e.participants?.includes(props.profile.countryId):scope.value==='past'?!!e.end:
    scope.value==='frozen'?e.chronicle?.phase==='Frozen':!e.end)
  .sort((a,b)=>(b.end??b.start??'').localeCompare(a.end??a.start??'')))
</script>

<template>
  <section class="station-register" aria-label="Regional stationing and conflicts">
    <details>
      <summary>Regional bases · {{ profile.stations?.length }}</summary>
      <p class="note">Regional estimates at the last monthly close. Markers represent regional totals. Costs are part of existing spending.</p>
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
        <strong>{{ a.guest }} → {{ a.host }} · {{ a.basis }}</strong>
        <p class="note">Simulated posting under a treaty framework</p>
        <p>{{ a.from }} – {{ a.ended ?? a.until }} <b>{{ a.reason ?? 'In force' }}</b></p>
        <p>Monthly host payment <b>{{ usd(a.feeUsd) }}</b></p>
        <p>Host support <b>{{ num(a.support) }}%</b></p>
      </article>
    </details>
    <details>
      <summary>World conflicts</summary>
      <select v-model="scope" aria-label="Conflict filter">
        <option value="open">Open crises and conflicts</option>
        <option value="local">Selected country</option>
        <option value="frozen">Frozen conflicts</option>
        <option value="past">Concluded episodes</option>
      </select>
      <p v-if="!episodes.length">No matching episodes.</p>
      <details v-for="e in episodes" :key="e.id">
        <summary>{{ e.sideA }} · {{ e.domestic ? 'Domestic' : e.sideB }} · <span>{{ e.chronicle?.phase ?? (e.fronts.length ? 'Opening conflict' : e.start ? 'Diplomatic standoff' : 'Political crisis') }}</span></summary>
        <strong>{{ e.name }}</strong>
        <p v-if="e.start||e.end">{{ e.start }} <b v-if="e.end">{{ e.end }}</b></p>
        <template v-if="e.chronicle">
          <h4 v-if="e.end">Postwar report</h4>
          <p v-if="e.chronicle.firstContact">First / last contact <b>{{ e.chronicle.firstContact }} / {{ e.chronicle.lastContact }}</b></p>
          <p v-else>No recorded combat days</p>
          <p>Days of fighting <b>{{ e.chronicle.days }}</b></p>
          <p>Regional days of fighting <b>{{ e.chronicle.frontDays }}</b></p>
          <p><span>Days without fighting</span> <b>{{ e.chronicle.quietDays }}</b></p>
          <p v-if="e.chronicle.seaContactDays"><span>Days in a shared sea sector</span> <b>{{ e.chronicle.seaContactDays }}</b></p>
          <p>Pauses / resumptions <b>{{ e.chronicle.pauses }} / {{ e.chronicle.resumptions }}</b></p>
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
          <p>Estimated additional spending <b>{{ usd(e.chronicle.costUsd) }}</b></p>
          <article v-if="e.chronicle.agreement">
            <strong>{{ e.chronicle.agreement.terms }}</strong>
            <p v-if="e.chronicle.agreement.observers">International observer mission</p>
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
              <p v-for="m in e.chronicle.timeline" :key="m.date">{{ m.date.slice(0,7) }} · {{ m.phase }} <b>{{ m.intensity }} / {{ monthlyMaximum(m.date) }}</b></p>
            </div>
          </details>
        </template>
        <article v-for="f in e.fronts" :key="f.id">
          <button type="button" @click="$emit('inspect',f.id,f.regionId)">{{ location(f.regionId) }} · {{ f.status }}</button>
          <p v-if="f.outcome||f.pauseReason">{{ f.outcome ?? f.pauseReason }}</p>
        </article>
      </details>
    </details>
    <details v-if="burden">
      <summary>Social costs and reconstruction</summary>
      <p class="note">Missing and captive personnel are counted separately from medical recovery.</p>
      <p>Missing / captive <b>{{ num(burden.missing) }} / {{ num(burden.captive) }}</b></p>
      <p>Long-term disability <b>{{ num(burden.disabled) }}</b></p>
      <p>Refugees abroad / hosted <b>{{ num(profile.fledAbroad??0) }} / {{ num(profile.sheltered??0) }}</b></p>
      <p>Indirect deaths <b>{{ num(burden.indirectDeaths) }}</b></p>
      <p>Trauma index <b>{{ pct(burden.trauma) }}</b></p>
      <p>Anti-war protests <b>{{ pct(burden.protests) }}</b></p>
      <p>Informal economy pressure <b>{{ pct(burden.informality) }}</b></p>
      <p>Reconstruction burden <b>{{ pct(burden.recovery) }}</b></p>
      <p>Debt attributed to conflicts <b>{{ usd(burden.emergencyDebtUsd) }}</b></p>
      <p>Net reconstruction aid <b>{{ usd(burden.aidUsd) }}</b></p>
      <p>Net reparations <b>{{ usd(burden.reparationsUsd) }}</b></p>
      <p>Net stationing payments <b>{{ usd(burden.hostFeesUsd) }}</b></p>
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
