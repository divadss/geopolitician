<script setup lang="ts">
import InsetAtlas from './InsetAtlas.vue'
import { computed, nextTick, ref, watch } from 'vue'
import type { SecurityProfile, Site } from './api'
import { copy } from './folio'
import { dateFormat, numberFormat } from './format'
import { formatMoney } from './money'
import { t } from './observer/locale'
import { fold, prefs } from './observer/preferences'
import RoutePages from './RoutePages.vue'

export type StationView = {
  query:string; branch:string; order:string; scope:string; page:number
  history:boolean; find:string; formation:string; timeline:number
}
const props = defineProps<{
  sites:Site[]; postings:SecurityProfile['postings']; location:(id:string)=>string; restore?:StationView
}>()
const query = ref(props.restore?.query ?? '')
const branch = ref(props.restore?.branch ?? '')
const order = ref(props.restore?.order ?? 'personnel')
const scope = ref(props.restore?.scope ?? '')
const page = ref(props.restore?.page ?? 1)
const history = ref(props.restore?.history ?? false)
const find = ref(props.restore?.find ?? '')
const formation = ref(props.restore?.formation ?? '')
const timeline = ref(props.restore?.timeline ?? 1)
defineExpose({ snapshot:():StationView => ({
  query:query.value, branch:branch.value, order:order.value, scope:scope.value, page:page.value,
  history:history.value, find:find.value, formation:formation.value, timeline:timeline.value,
}) })
const num = numberFormat({maximumFractionDigits:0}).format
const pct = numberFormat({style:'percent',maximumFractionDigits:1}).format
const dates = dateFormat({day:'numeric', month:'short', year:'numeric', timeZone:'UTC'})
const date = (value:string) => dates.format(new Date(value+'T00:00:00Z'))
const usd = (n:number) => formatMoney(n,'USD',1)
const selected = computed(() => !!query.value || !!branch.value || !!scope.value || order.value !== 'personnel')
const entries = computed(() => props.sites.map(s => {
  const name = props.location(s.region)
  const country = props.location(s.country)
  const host = props.location(s.host)
  const people = s.permanent + s.temporary
  return { s, name, country, host, people,
    key:fold([name,country,host,s.region,s.country,s.host,t(s.branch)].join(' ')) }
}))
const rows = computed(() => {
  const words = fold(query.value).split(/\s+/).filter(Boolean)
  const compare = new Intl.Collator(prefs.language).compare
  return entries.value.filter(({s,key,people}) =>
    (!branch.value || s.branch===branch.value) &&
    (scope.value==='foreign' ? s.country!==s.host : scope.value==='home' ? s.country===s.host :
      scope.value==='overflow' ? people>s.capacity : true) && words.every(w=>key.includes(w))
  ).sort((a,b) => (order.value==='personnel' ? b.people-a.people : order.value==='capacity' ? b.s.capacity-a.s.capacity :
    order.value==='condition' ? a.s.condition-b.s.condition : 0) || compare(a.name,b.name) || compare(a.country,b.country))
})
watch([query,branch,scope,order],()=>page.value=1)
function reset() {
  query.value = branch.value = scope.value = ''
  order.value = 'personnel'
}

// A posting is a dated observation. Do not sum successive postings as if
// they were different units, or infer a new deployment from a name alone.
const records = computed(() => {
  if (!history.value) return []
  return (props.postings ?? []).map(p => {
    const name = props.location(p.region)
    const owner = p.formation.split('/',1)[0]!
    const country = props.location(owner)
    const since = date(p.since)
    return { p, name, country, since, key:fold([p.formation, p.region, country, name, since, p.since].join(' ')) }
  }).sort((a,b) => b.p.since.localeCompare(a.p.since))
})
const matching = computed(() => {
  const words = fold(find.value).split(/\s+/).filter(Boolean)
  return records.value.filter(({p,key}) => (!formation.value || p.formation===formation.value) && words.every(w=>key.includes(w)))
})
watch([find,formation],()=>timeline.value=1)
const postingHeader = ref<HTMLElement>()
async function track(unit:string) {
  find.value = ''
  formation.value = unit
  await nextTick()
  postingHeader.value?.scrollIntoView({block:'start'})
  postingHeader.value?.focus({preventScroll:true})
}
</script>

<template>
  <div class="route-reader station-directory">
    <div v-if="sites.length" class="route-filters">
      <input v-model="query" type="search" :aria-label="copy('Search bases','Hledat základnu')" :placeholder="copy('Region, host or country','Region, hostitel nebo stát')">
      <select v-model="branch" aria-label="Base category">
        <option value="">All services</option>
        <option value="Land">Ground forces</option>
        <option value="Air">Air force</option>
        <option value="Navy">Navy</option>
        <option value="Joint">Joint services</option>
      </select>
      <select v-model="scope" :aria-label="copy('Base presence','Typ přítomnosti')">
        <option value="">{{ copy('All bases','Všechna místa') }}</option>
        <option value="home">Domestic</option>
        <option value="foreign">{{ copy('Foreign','Zahraniční') }}</option>
        <option value="overflow">{{ copy('Over capacity','Nad kapacitou') }}</option>
      </select>
      <select v-model="order" :aria-label="copy('Sort bases','Seřadit základny')">
        <option value="personnel">{{ copy('Most personnel','Nejvíc vojáků') }}</option>
        <option value="capacity">{{ copy('Largest capacity','Největší kapacita') }}</option>
        <option value="condition">{{ copy('Worst condition','Nejhorší stav') }}</option>
        <option value="name">{{ copy('Region A–Z','Region A–Z') }}</option>
      </select>
    </div>
    <RoutePages v-if="sites.length" v-slot="{start,end}" v-model="page" kind="stations" :summary="copy('Present / capacity','Přítomní / kapacita')" :count="rows.length" :total="sites.length" :active="selected" @reset="reset">
      <p v-if="!rows.length">{{ copy('No bases match these filters.','Filtrům neodpovídá žádná základna.') }}</p>
      <InsetAtlas
        v-if="rows.slice(start,end).some(r=>r.s.country!==r.s.host)" stations wide
        :ids="rows.slice(start,end).filter(r=>r.s.country!==r.s.host).map(r=>r.s.region)" :label="copy('Foreign bases','Zahraniční základny')"
      />
      <details v-for="{s,name,country,host,people} in rows.slice(start,end)" :key="s.id" class="base-entry">
        <summary>
          {{ name }} · {{ t(s.branch) }}
          <span class="entry-line">
            <span>{{ country }}<template v-if="s.host!==s.country"> → {{ host }}</template></span>
            <b :title="copy('Present / capacity','Přítomní / kapacita')" :class="{over:people>s.capacity}">
              <span class="sr-only">{{ copy('Present / capacity','Přítomní / kapacita') }} </span>{{ num(people) }} / {{ num(s.capacity) }}
            </b>
          </span>
        </summary>
        <p>{{ t(s.status) }} <strong>{{ t(s.host===s.country ? 'Domestic' : 'Foreign presence') }}</strong></p>
        <p v-if="s.shared">Shared civil use</p>
        <p>Permanent / temporary <b>{{ num(s.permanent) }} / {{ num(s.temporary) }}</b></p>
        <p>Capacity <b>{{ num(s.capacity) }}</b></p>
        <progress v-if="s.capacity>0" :max="s.capacity" :value="Math.min(people,s.capacity)" aria-label="Occupancy" />
        <p v-if="people>s.capacity" class="over">Temporary overflow <b>+{{ num(people-s.capacity) }}</b></p>
        <p>Site condition <b>{{ pct(s.condition) }}</b></p>
        <p>Operations / construction <b>{{ usd(s.operationsUsd) }} / {{ usd(s.constructionUsd) }}</b></p>
        <p>Civilian jobs <b>{{ num(s.civilJobs) }}</b></p>
        <p>Local support <b>{{ num(s.publicSupport) }}%</b></p>
        <details v-if="s.history.length">
          <summary>Staffing history</summary>
          <p v-for="h in s.history" :key="h.date">{{ date(h.date) }} · {{ t(h.status) }} <b>{{ num(h.personnel) }}</b></p>
        </details>
      </details>
    </RoutePages>
    <p v-else>{{ copy('No bases recorded here.','Na tomto území nejsou evidovány žádné základny.') }}</p>
    <details v-if="postings?.length" class="posting-history" :open="history" @toggle="history=($event.currentTarget as HTMLDetailsElement).open">
      <summary ref="postingHeader"><span>Formation history</span> · {{ num(postings.length) }}</summary>
      <template v-if="history">
        <p class="note">{{ copy('Newest postings first. Personnel counts apply on the date shown.','Nejnovější záznamy jsou nahoře. Počty vojáků platí k uvedenému datu.') }}</p>
        <div class="route-filters">
          <input v-model="find" type="search" :aria-label="copy('Search postings','Hledat v historii umístění')" :placeholder="copy('Region, date or unit','Region, datum nebo jednotka')">
        </div>
        <p v-if="formation">{{ copy('Selected formation','Vybraná formace') }} <b>{{ formation }}</b></p>
        <RoutePages v-slot="{start,end}" v-model="timeline" kind="postings" :count="matching.length" :total="postings.length" :active="!!find || !!formation" @reset="track('')">
          <p v-if="!matching.length">{{ copy('No matching records.','Žádné odpovídající záznamy.') }}</p>
          <details v-for="{p,name,country,since} in matching.slice(start,end)" :key="p.formation+'/'+p.since" class="posting">
            <summary>
              {{ name }} · {{ country }}
              <span class="entry-line"><time :datetime="p.since">{{ since }}</time>
                <b>{{ copy('Personnel','Vojáci') }} · {{ num(p.personnel) }}</b>
              </span>
            </summary>
            <p>{{ copy('Formation ID','Označení formace') }} <b>{{ p.formation }}</b></p>
            <button type="button" class="text-button" @click="track(formation ? '' : p.formation)">
              {{ formation ? copy('All formations','Všechny formace') : copy('Only this formation','Pouze tato formace') }}
            </button>
          </details>
        </RoutePages>
      </template>
    </details>
  </div>
</template>

<style scoped>
.station-directory { min-width:0; margin-bottom:10px; }
details { border-bottom:1px solid var(--line); padding-block:6px; }
summary { color:var(--mint); font-weight:600; cursor:pointer; line-height:1.55; }
details details { margin-inline-start:6px; }
p, .entry-line { display:flex; flex-wrap:wrap; align-items:baseline; gap:4px 10px; justify-content:space-between; }
p { margin:7px 0; }
.entry-line, .note { color:var(--muted); font-size:.94em; font-weight:400; }
.entry-line b { color:var(--text); }
progress { width:100%; accent-color:var(--mint); }
p.over,.entry-line .over { color:var(--bad); }
.posting-history { margin-top:12px; }
.posting-history>summary { color:var(--text); }
.posting .text-button { color:var(--blue-ink); }
@container (max-width:560px) {
  .station-directory .route-filters { grid-template-columns:repeat(2,minmax(0,1fr)); }
  .station-directory .route-filters select:last-child { grid-column:1/-1; }
}
</style>
