<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import type { Country, CountryProgress } from './api'
import { copy } from './folio'
import { numberFormat } from './format'
import { flagAsset } from './map-assets'
import { formatMoney } from './money'
import { t } from './observer/locale'
import { countrySearchKey, displayCountry, fold, prefs } from './observer/preferences'
import RouteFilters from './RouteFilters.vue'
import RoutePages from './RoutePages.vue'

const props = defineProps<{ report:CountryProgress; countries:Country[] }>()
const opened = ref(false)
const page = ref(1)
const search = ref('')
const number = numberFormat({maximumFractionDigits:1}).format
const measures = computed(() => ({
  residents:copy('Living abroad','Žijí v zahraničí'),
  qualified:copy('Skilled residents','Kvalifikovaní'),
  temporaryWorkers:copy('Temporary workers','Dočasní pracovníci'),
  pendingReturns:copy('Awaiting return','Čekají na návrat'),
  integrating:copy('Settling in','V procesu integrace'),
  returned:copy('Returns','Návraty'),
  skilledReturns:copy('Skilled returnees','Návraty kvalifikovaných'),
  skilledDepartures:t('Skilled departures'),
  savingsBroughtHomeUsd:t('Savings brought home'),
}))
type Measure = keyof typeof measures.value
type Community = CountryProgress['diaspora'][number]
const order = ref<Measure>('residents')
const show = ref<Measure|''>('')
const active = computed(() => !!search.value || !!show.value || order.value !== 'residents')
const byHost = computed(() => new Map(props.countries.map(country => [country.id,country])))
const rows = computed(() => props.report.diaspora.map(row => {
  const host = byHost.value.get(row.host)
  return { row, name:host ? displayCountry(host) : row.host, flag:host?.flag,
    key:host ? countrySearchKey(host) : fold(row.host) }
}))
const filtered = computed(() => {
  const words = fold(search.value).split(/\s+/).filter(Boolean)
  const byName = new Intl.Collator(prefs.language)
  const field = order.value
  return rows.value.filter(({row,key}) => (!show.value || (row[show.value] ?? 0)>0) && words.every(word => key.includes(word)))
    .sort((a,b) => (b.row[field] ?? 0) - (a.row[field] ?? 0) || byName.compare(a.name,b.name))
})
const value = (key:Measure, n:number) => key === 'savingsBroughtHomeUsd' ? formatMoney(n,'USD',1) : number(n)
const total = computed(() => {
  const field = order.value
  return measures.value[field] + ' · ' + value(field,filtered.value.reduce((sum,{row}) => sum+(row[field] ?? 0),0))
})
const fields:Measure[] = ['residents','qualified','temporaryWorkers','pendingReturns','integrating']
const monthly:Measure[] = ['skilledDepartures','returned','skilledReturns','savingsBroughtHomeUsd']
function items(row:Community) {
  return fields.filter(key => key === 'residents' || key === 'qualified' || row[key])
}
watch([search, order, show], () => { page.value = 1 })
function reset() {
  search.value = show.value = ''
  order.value = 'residents'
}
</script>

<template>
  <details class="diaspora" @toggle.self="opened=($event.target as HTMLDetailsElement).open">
    <summary><span>{{ t('Diaspora and returns') }}</span><template v-if="report.diaspora.length"> · {{ report.diaspora.length }}</template></summary>
    <div v-if="opened" class="route-reader" role="region" :aria-label="t('Diaspora and returns')">
      <p>{{ t('Net skilled migration') }} <b>{{ number(report.skillBalance) }}</b></p>
      <p v-if="!report.diaspora.length">{{ t('No recorded diaspora yet.') }}</p>
      <template v-else>
        <RouteFilters v-if="rows.length>6 || active" :applied="[show, order!=='residents'].filter(Boolean).length">
          <template #search>
            <input
              v-model="search" type="search" autocomplete="off" :aria-label="copy('Find a host country','Hledat hostitelskou zemi')"
              :placeholder="copy('Country name or code','Název nebo kód země')"
            >
          </template>
          <select v-model="show" :aria-label="copy('Countries with recorded activity','Státy s nenulovou hodnotou')">
            <option value="">{{ t('All countries') }}</option>
            <option v-for="(label,key) in measures" :key="key" :value="key">{{ label }} &gt; 0</option>
          </select>
          <select v-model="order" :aria-label="copy('Sort host countries by','Řazení hostitelských zemí')">
            <option v-for="(label,key) in measures" :key="key" :value="key">{{ label }}</option>
          </select>
        </RouteFilters>
        <RoutePages v-slot="{start,end}" v-model="page" kind="countries" :count="filtered.length" :total="rows.length" :active="active" :summary="total" @reset="reset">
          <p v-if="!filtered.length">{{ copy('No countries match these filters.','Žádná země neodpovídá filtrům.') }}</p>
          <details v-for="{row,name,flag} in filtered.slice(start,end)" :key="row.host" class="community">
            <summary>
              <svg v-if="flag" viewBox="0 0 640 480" aria-hidden="true"><use :href="flagAsset(flag)" width="100%" height="100%" /></svg>
              <span>{{ name }}</span>
              <b>{{ value(order,row[order] ?? 0) }}</b>
            </summary>
            <dl>
              <div v-for="key in items(row)" :key="key"><dt>{{ measures[key] }}</dt><dd>{{ number(row[key] ?? 0) }}</dd></div>
            </dl>
            <small>{{ copy('Last settled month','Za poslední uzavřený měsíc') }}</small>
            <dl>
              <div v-for="key in monthly" :key="key"><dt>{{ measures[key] }}</dt><dd>{{ value(key,row[key] ?? 0) }}</dd></div>
            </dl>
          </details>
        </RoutePages>
      </template>
    </div>
  </details>
</template>

<style scoped>
.diaspora p { display:flex; flex-wrap:wrap; justify-content:space-between; gap:4px; margin:8px 0 }
.diaspora .community { border-top:1px solid var(--line); margin:0; padding:0 }
.diaspora .community > summary { display:flex; align-items:center; gap:7px; min-height:44px; padding-block:6px; font-size:14px }
.community summary svg { width:22px; height:auto; flex:none; border:1px solid var(--line); margin:0 }
.community summary span { min-width:0; overflow-wrap:anywhere }
.community summary b { max-width:45%; margin-inline-start:auto; text-align:end; font-variant-numeric:tabular-nums; overflow-wrap:anywhere }
.community small { color:var(--muted); font-weight:600 }
.community dl { margin:2px 0 12px }
</style>
