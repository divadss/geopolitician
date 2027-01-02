<script setup lang="ts">
import InsetAtlas from './InsetAtlas.vue'
import { computed, ref, watch } from 'vue'
import type { FoodMarket, World } from './api'
import { copy } from './folio'
import { numberFormat, percentLabel } from './format'
import { t } from './observer/locale'
import { countryOfPlace, localPlace, localRegion } from './observer/place-names'
import { countrySearchKey, displayCountry, fold } from './observer/preferences'
import RouteFilters from './RouteFilters.vue'
import RoutePages from './RoutePages.vue'

type Route = FoodMarket['routes'][number] | World['migrationRoutes'][number] | NonNullable<World['displacementRoutes']>[number]
const props = defineProps<{
  kind:'food'|'migration'|'displacement'; routes:Route[]; scope:ReadonlySet<string>; label:string; expanded?:boolean
}>()
const emit = defineEmits<{ cause:[id:string] }>()
const opened = ref(!!props.expanded)
const search = ref('')
const direction = ref('')
const activity = ref('')
const order = ref('amount')
const page = ref(1)
const number = numberFormat({ maximumFractionDigits:2 })
const small = numberFormat({ maximumSignificantDigits:2 })
const amount = (n:number) => (n > 0 && n < 0.01 ? small : number).format(n)
const active = computed(() => !!search.value || !!direction.value || !!activity.value || order.value !== 'amount')
watch([search, direction, activity, order], () => { page.value = 1 })
function reset() {
  search.value = direction.value = activity.value = ''
  order.value = 'amount'
}

// Resolve each endpoint once per issue. Older snapshots can lack the two IDs.
// A region name alone is ambiguous, so never infer a direction from its spelling.
const connections = computed(() => {
  if (!opened.value) return []
  const places = new Map<string,{name:string; key:string; country:string}>()
  function endpoint(id:string | undefined, name:string) {
    const saved = id && places.get(id)
    if (saved) return saved
    const country = id && countryOfPlace(id)
    const translated = id ? localRegion({ id, name }) : localPlace(name)
    const place = {
      name:translated,
      country:id && country && !props.scope.has(id) ? displayCountry(country) : '',
      key:fold([id, name, translated, country && countrySearchKey(country)].join(' ')),
    }
    if (id) places.set(id, place)
    return place
  }
  return props.routes.map(route => {
    const a = 'capacity' in route ? route.from.id : route.fromId
    const b = 'capacity' in route ? route.to.id : route.toId
    const from = endpoint(a, typeof route.from === 'string' ? route.from : route.from.name)
    const to = endpoint(b, typeof route.to === 'string' ? route.to : route.to.name)
    const internalFrom = a && props.scope.has(a)
    const internalTo = b && props.scope.has(b)
    const flow = !a || !b ? '' : internalFrom && internalTo ? 'local' : internalFrom ? 'out' : internalTo ? 'in' : ''
    const ship = 'capacity' in route && route.shipping
    const ports = ship ? fold([ship.fromPort, ship.toPort, localPlace(ship.fromPort), localPlace(ship.toPort)].join(' ')) : ''
    const volume = 'capacity' in route ? route.delivered : 'moved' in route ? route.moved : route.away
    const emergency = ship && ship.emergencyImport && volume > 0
    return { a,b,route, from, to, ports, flow, volume, emergency, id:'id' in route ? route.id : a + '/' + b }
  })
})
const directions = computed(() => new Set(connections.value.map(row => row.flow)))
const words = computed(() => fold(search.value).split(/\s+/).filter(Boolean))
const visible = computed(() => {
  const rows = connections.value.filter(row => {
    if (direction.value && row.flow !== direction.value) return false
    if ((activity.value === 'busy' && !row.volume) || (activity.value === 'empty' && row.volume)) return false
    if (activity.value === 'sea' && !row.ports) return false
    if (activity.value === 'emergency' && !row.emergency) return false
    return words.value.every(word => row.from.key.includes(word) || row.to.key.includes(word) || row.ports.includes(word))
  })
  function score({ route, volume }:typeof rows[number]) {
    if ('capacity' in route && order.value === 'capacity') return route.capacity
    if ('capacity' in route && order.value === 'share') return route.capacity > 0 ? volume / route.capacity : 0
    if ('moved' in route && order.value === 'requested') return route.requested
    if ('displaced' in route && order.value === 'recent') return route.displaced
    if ('returned' in route && order.value === 'returned') return route.returned
    return volume
  }
  return rows.sort((a,b) => score(b) - score(a) || b.volume - a.volume)
})
const measure = computed(() => props.kind === 'food' ? t('Dispatched') : props.kind === 'migration' ? t('Moved') : copy('Away from home','Mimo domov'))
const summary = computed(() => {
  const total = visible.value.reduce((sum,row) => sum + row.volume,0)
  return measure.value + ' ' + amount(total) + (props.kind === 'food' ? ' · ' + t('Food units') : '')
})
</script>

<template>
  <details class="regional-routes" :open="opened" @toggle.self="opened=($event.target as HTMLDetailsElement).open">
    <summary><span>{{ label }}</span> · {{ number.format(routes.length) }}</summary>
    <div v-if="opened" class="route-reader" role="region" :aria-label="label">
      <RouteFilters v-if="routes.length>6 || active" :applied="[direction,activity,order!=='amount'].filter(Boolean).length">
        <template #search>
          <input
            v-model="search" type="search" autocomplete="off" :aria-label="copy('Find a route','Hledat trasu')"
            :placeholder="kind==='food' ? copy('Region, country, port','Region, země, přístav') : copy('Region or country','Region nebo země')"
          >
        </template>
        <select v-if="directions.size>1 || direction" v-model="direction" :aria-label="copy('Direction','Směr')">
          <option value="">{{ copy('All directions','Všechny směry') }}</option>
          <option v-if="directions.has('in') || direction==='in'" value="in">{{ copy('Inbound','Příchozí') }}</option>
          <option v-if="directions.has('out') || direction==='out'" value="out">{{ copy('Outbound','Odchozí') }}</option>
          <option v-if="directions.has('local') || direction==='local'" value="local">{{ copy('Internal','Vnitřní') }}</option>
        </select>
        <select v-model="activity" :aria-label="copy('Route status','Stav trasy')">
          <option value="">{{ copy('All routes','Všechny trasy') }}</option>
          <option value="busy">{{ kind==='displacement' ? copy('Still away','Stále mimo domov') : copy('With movement','S přesunem') }}</option>
          <option value="empty">{{ kind==='displacement' ? copy('Nobody away','Nikdo mimo domov') : copy('No movement','Bez přesunů') }}</option>
          <option v-if="kind==='food' && (activity==='sea' || connections.some(row => row.ports))" value="sea">{{ t('By sea') }}</option>
          <option v-if="kind==='food' && (activity==='emergency' || connections.some(row => row.emergency))" value="emergency">{{ copy('Emergency purchases','Nouzové nákupy') }}</option>
        </select>
        <select v-model="order" :aria-label="copy('Sort routes by','Řazení tras')">
          <option value="amount">{{ measure }}</option>
          <template v-if="kind==='food'">
            <option value="capacity">{{ t('Capacity') }}</option>
            <option value="share">{{ copy('Utilization','Vytížení') }}</option>
          </template>
          <option v-else-if="kind==='migration'" value="requested">{{ t('Requested moves') }}</option>
          <template v-else>
            <option value="recent">{{ t('Newly displaced') }}</option>
            <option value="returned">{{ t('Returns home') }}</option>
          </template>
        </select>
      </RouteFilters>
      <RoutePages v-slot="{start,end}" v-model="page" :count="visible.length" :total="routes.length" :active="active" :summary="summary" @reset="reset">
        <p v-if="!visible.length" class="scope-note">{{ copy('No routes match these filters.','Žádná trasa neodpovídá filtrům.') }}</p>
        <p v-else-if="kind==='food'" class="scope-note">{{ t('Dispatched / capacity') }}</p>
        <InsetAtlas v-if="kind==='migration'" :ids="[]" wide directed :routes="visible.slice(start,end).flatMap(r=>r.a&&r.b&&r.volume>0?[[r.a,r.b]]:[])" :label="label" />
        <ol v-if="visible.length" :start="start+1">
          <li v-for="{id,from,to,flow,route} in visible.slice(start,end)" :key="id">
            <b>{{ from.name }} → {{ to.name }}</b>
            <small v-if="from.country || to.country">
              <template v-if="flow==='in'">{{ copy('Inbound','Příchozí') }} · </template>
              <template v-if="flow==='out'">{{ copy('Outbound','Odchozí') }} · </template>
              {{ from.country || to.country }}
            </small>
            <template v-if="'capacity' in route">
              <small v-if="route.shipping?.emergencyImport && route.delivered > 0">{{ copy('Emergency purchase','Nouzový nákup') }}</small>
              <small v-if="route.shipping">
                <template v-if="route.shipping.accessKm">{{ number.format(route.shipping.accessKm) }} km → </template>
                {{ localPlace(route.shipping.fromPort) }} ⚓ {{ localPlace(route.shipping.toPort) }}
                <template v-if="route.shipping.transferKm"> → {{ number.format(route.shipping.transferKm) }} km</template>
              </small>
              <span>{{ amount(route.delivered) }} / {{ amount(route.capacity) }}</span>
              <small v-if="route.capacity" class="regional-share"> · {{ percentLabel(route.delivered / route.capacity) }}</small>
            </template>
            <template v-else-if="'moved' in route">
              <span>{{ t('Moved') }} {{ number.format(route.moved) }} · {{ t('Requested moves') }} {{ number.format(route.requested) }}</span>
              <button v-if="route.causeId" type="button" class="text-button" @click="emit('cause', route.causeId)">View dispatch</button>
            </template>
            <template v-else>
              <span>{{ number.format(route.away) }} {{ t('away from home') }}</span>
              <small>{{ copy('Last month','Minulý měsíc') }} · {{ t('Newly displaced') }} {{ number.format(route.displaced) }} · {{ t('Returns home') }} {{ number.format(route.returned) }}</small>
            </template>
          </li>
        </ol>
      </RoutePages>
    </div>
  </details>
</template>

<style scoped>
.regional-routes ol { margin:0; padding:0; list-style:none }
.regional-routes li { border-top:1px solid var(--line); padding-block:8px; font-size:14px; line-height:1.45; overflow-wrap:anywhere }
.regional-routes b,.regional-routes li small { display:block }
.regional-routes li small { font-size:13px; color:var(--muted) }
.regional-routes .regional-share { display:inline }
.regional-routes li .text-button { display:block; padding:3px 0; color:var(--blue-ink) }
</style>
