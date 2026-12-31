<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import type { CivilTerminal, TerminalMovement, TerminalTraffic } from './api'
import { copy } from './folio'
import { numberFormat, durationLabel } from './format'
import { t } from './observer/locale'
import { countryOfPlace, localPlace, localTerritory } from './observer/place-names'
import { countrySearchKey, fold } from './observer/preferences'
import { terminalLinks } from './terminal-movements'
import RoutePages from './RoutePages.vue'

const props = defineProps<{
  current:string
  routes:TerminalMovement[]
  byId:ReadonlyMap<string,CivilTerminal>
  categories:{key:TerminalTraffic;label:string}[]
}>()
const emit = defineEmits<{ cause: [id:string]; visit:[id:string,region:string] }>()
const numbers = numberFormat({ maximumFractionDigits:2 })
const precise = numberFormat({ maximumSignificantDigits:2 })
const amount = (n:number) => (n > 0 && n < 0.01 ? precise : numbers).format(n)
const usd = numberFormat({ style:'currency', currency:'USD', maximumFractionDigits:0 })
const search = ref('')
const input = ref<HTMLInputElement>()
const traffic = ref<TerminalTraffic|''>('')
const direction = ref<'in'|'out'|''>('')
const connections = computed(() => terminalLinks(props.routes))
const activity = ref<'busy'|'gap'|'idle'|''>('')
const page = ref(1)
const active = computed(() => !!search.value || !!traffic.value || !!direction.value || !!activity.value)
const words = computed(() => fold(search.value).split(/\s+/).filter(Boolean))
const shortage = (row:Pick<TerminalMovement,'requested'|'delivered'>) => row.requested > row.delivered + 0.000001
const labels = computed(() => new Map(props.categories.map(c => [c.key,t(c.label)])))
const categories = computed(() => props.categories.filter(c => connections.value.some(r => r.traffic === c.key)))
const partners = computed(() => {
  const links = new Map<string,{name:string;country:string;region:string;key:string}>()
  for (const route of connections.value) {
    const id = route.fromTerminalId === props.current ? route.toTerminalId : route.fromTerminalId
    if (links.has(id)) continue
    const terminal = props.byId.get(id)
    const region = terminal?.regionId ?? ''
    const name = localPlace(terminal?.name || id)
    const country = countryOfPlace(region)
    links.set(id, {name,region,country:country ? localTerritory(country.id) : '',
      key:fold([name,terminal?.name,country && countrySearchKey(country),region,localTerritory(region)].join(' '))})
  }
  return links
})
const rows = computed(() => {
  const links = connections.value.flatMap(row => {
    const out = row.fromTerminalId === props.current
    if (direction.value && direction.value !== (out ? 'out' : 'in')) return []
    if (traffic.value && traffic.value !== row.traffic) return []
    if (activity.value === 'gap' && !shortage(row)) return []
    if (activity.value === 'idle' && (row.requested || row.delivered)) return []
    if (activity.value === 'busy' && !row.delivered) return []
    const id = out ? row.toTerminalId : row.fromTerminalId
    const partner = partners.value.get(id)!
    if (!words.value.every(term => partner.key.includes(term))) return []
    return [{ row, id, partner, out }]
  })
  // Each traffic class has a different unit. Rank volumes only inside it.
  const priority = props.categories.map(c => c.key)
  return links.sort(({row:a},{row:b}) => {
    if (a.traffic !== b.traffic) return priority.indexOf(a.traffic) - priority.indexOf(b.traffic)
    if (activity.value === 'gap') return (b.requested - b.delivered) - (a.requested - a.delivered)
    return b.delivered - a.delivered
  })
})
watch([search,traffic,direction,activity], () => { page.value = 1 })
function reset() {
  search.value = ''
  traffic.value = ''
  direction.value = ''
  activity.value = ''
  page.value = 1
  input.value?.focus({ preventScroll:true })
}
</script>

<template>
  <section class="terminal-routes route-reader" aria-labelledby="connections">
    <h3 id="connections">Connected routes</h3>
    <div v-if="connections.length > 6 || active" class="route-filters">
      <input
        ref="input" v-model="search" type="search" autocomplete="off"
        :placeholder="copy('Other terminal, region or country','Druhý terminál, region nebo země')"
        :aria-label="copy('Find a connection','Hledat spojení')"
      >
      <select v-model="direction" :aria-label="copy('Direction','Směr')">
        <option value="">{{ copy('Both ways','Oba směry') }}</option>
        <option value="in">{{ copy('Inbound','Příchozí') }}</option>
        <option value="out">{{ copy('Outbound','Odchozí') }}</option>
      </select>
      <select v-if="categories.length>1 || traffic" v-model="traffic" :aria-label="copy('Traffic type','Druh přepravy')">
        <option value="">{{ copy('All traffic','Veškerá přeprava') }}</option>
        <option v-if="traffic && !categories.some(c=>c.key===traffic)" :value="traffic">{{ labels.get(traffic) }} · 0</option>
        <option v-for="c in categories" :key="c.key" :value="c.key">{{ labels.get(c.key) }}</option>
      </select>
      <select v-model="activity" :aria-label="copy('Route status','Stav trasy')">
        <option value="">{{ copy('All activity','Veškerý provoz') }}</option>
        <option value="busy">{{ copy('With traffic','S provozem') }}</option>
        <option value="gap">{{ copy('Unmet demand','Nepokrytá poptávka') }}</option>
        <option value="idle">{{ copy('No requests','Bez poptávky') }}</option>
      </select>
    </div>
    <RoutePages
      v-slot="{start,end}" v-model="page" :count="rows.length" :total="connections.length" :active="active"
      @reset="reset"
    >
      <p v-if="!rows.length">{{ copy('No connections match these filters.', 'Těmto filtrům neodpovídá žádné spojení.') }}</p>
      <table v-else aria-label="Connected terminal routes">
        <thead><tr><th scope="col">{{ copy('Other terminal','Druhý terminál') }}</th><th scope="col">Handled / requested</th></tr></thead>
        <tbody>
          <tr v-for="{row, id, partner, out} in rows.slice(start,end)" :key="row.key">
            <th scope="row">
              <small>{{ out ? copy('Outbound','Odchozí') : copy('Inbound','Příchozí') }} · {{ labels.get(row.traffic) }}</small>
              <button
                v-if="partner.region" type="button" class="text-button destination"
                :aria-label="copy('Open terminal','Otevřít terminál') + ' · ' + partner.name"
                @click="emit('visit',id,partner.region)"
              >{{ partner.name }}</button>
              <b v-else>{{ partner.name }}</b>
              <small v-if="partner.country">{{ partner.country }}<template v-if="partner.name !== localTerritory(partner.region)"> · {{ localTerritory(partner.region) }}</template></small>
            </th>
            <td>
              {{ amount(row.delivered) }} / {{ amount(row.requested) }}
              <small v-if="shortage(row)" class="shortage">
                {{ copy('Unmet','Chybí') }} · {{ amount(row.requested - row.delivered) }}
              </small>
              <component :is="row.movements.length > 1 ? 'details' : 'div'" class="route-records">
                <summary v-if="row.movements.length > 1">{{ copy('Records','Záznamy') }} · {{ row.movements.length }}</summary>
                <div v-for="(record,i) in row.movements" :key="i">
                  <template v-if="row.movements.length > 1">{{ amount(record.delivered) }} / {{ amount(record.requested) }}</template>
                  <button v-if="record.causeId" class="text-button" @click="emit('cause', record.causeId)">Why?</button>
                  <template v-if="record.withoutRestriction != null">
                    <br>Usual throughput {{ amount(record.withoutRestriction) }}
                    <br>Equivalent handling delay {{ durationLabel(record.equivalentDelayDays, 'day') }}
                    <template v-if="record.foregoneReceiptsMillionsUsd > 0">
                      <br>Gross receipts forgone {{ usd.format(record.foregoneReceiptsMillionsUsd * 1_000_000) }}
                    </template>
                  </template>
                  <template v-if="record.deferredEnergy > 0"><br>Energy awaiting shipment {{ amount(record.deferredEnergy) }}</template>
                  <template v-if="record.recoveredEnergy > 0"><br>Deferred energy delivered {{ amount(record.recoveredEnergy) }}</template>
                </div>
              </component>
            </td>
          </tr>
        </tbody>
      </table>
    </RoutePages>
  </section>
</template>

<style scoped>
.terminal-routes table { table-layout:fixed; width:100% }
.terminal-routes th:first-child { width:56%; text-align:left }
.terminal-routes :is(td,th) { vertical-align:top; white-space:normal; overflow-wrap:anywhere; padding-block:8px; line-height:1.35 }
.terminal-routes .destination { display:block; font-size:var(--copy); color:var(--blue-ink); padding:4px 0; min-height:32px; text-align:left; white-space:normal; line-height:1.3; overflow-wrap:anywhere }
.terminal-routes .destination:hover { text-decoration:underline }
.terminal-routes tbody small { display:block; font-weight:400; color:var(--muted); font-size:13px }
.terminal-routes .shortage { color:var(--mint); margin-block:4px }
.terminal-routes .route-records summary { min-height:32px; text-align:left; font-size:13px }
.route-records > div+div { border-top:1px solid var(--line); padding-block:4px }
</style>
