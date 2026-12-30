<script setup lang="ts">
import CountryField from '../CountryField.vue'
import { computed, nextTick, onMounted, onUnmounted, ref, watch } from 'vue'
import { t } from '../observer/locale'
import { localCountry, localRegion } from '../observer/place-names'
import { amount, change, decimal, ratio, place } from './catalog'
import { explain } from './messages'
import type { Offer, Region } from './model'
import RegionInset from './RegionInset.vue'

const props = defineProps<{ regions: Region[]; region: string; selectedCountry?: string; offer?: Offer; credits: number; pending: boolean }>()
const emit = defineEmits<{ pick: [region: string] }>()
const filter = ref('')
const country = ref(props.offer?.parent ?? props.selectedCountry ?? '')
const cheap = ref(false)
const maximum = ref(70)
const normalize = (s: string) => s.normalize('NFD').replace(/\p{M}/gu, '').toLowerCase().trim()
const directory = computed(() => {
  const regions = props.regions.map(r => {
    const territory = localCountry(r.country)
    const name = localRegion(r)
    return { ...r, territory, name, key: normalize([r.id, name, r.name, territory, r.country].join(' ')) }
  })
  return regions.sort((a, b) => a.territory.localeCompare(b.territory) || a.name.localeCompare(b.name))
})
const countries = computed(() => [...new Map(directory.value.map(r => [r.parent, r.territory]))])
const matches = computed(() => {
  const query = normalize(filter.value)
  return directory.value.filter(r => (!country.value || r.parent === country.value) &&
    (!cheap.value || r.credits <= props.credits) && (!query || r.key.includes(query)))
})
const available = computed(() => new Set(props.regions.map(r => r.id)))
const choices = ref<HTMLElement>()
let sizes: ResizeObserver | undefined
function reveal() {
  const root = choices.value, item = root?.querySelector<HTMLElement>('[aria-pressed=true]')
  if (!root || !item) return
  const delta = item.getBoundingClientRect().top - root.getBoundingClientRect().top
  if (delta < 0 || delta + item.offsetHeight > root.clientHeight) root.scrollTop += delta - (root.clientHeight - item.offsetHeight) / 2
}
onMounted(() => {
  sizes = new ResizeObserver(reveal)
  if (choices.value) sizes.observe(choices.value)
})
onUnmounted(() => sizes?.disconnect())
watch(() => props.region, () => { void nextTick(reveal) })
const visible = computed(() => {
  const page = matches.value.slice(0, maximum.value)
  if (props.region && !page.some(r => r.id === props.region)) {
    const current = matches.value.find(r => r.id === props.region)
    if (current) page.unshift(current)
  }
  return page
})
watch([filter, country, cheap], () => {
  maximum.value = 70
  if (props.region && !matches.value.some(r => r.id === props.region)) emit('pick', '')
  if (choices.value) choices.value.scrollTop = 0
})
function fromMap(id: string) {
  const candidate = props.regions.find(r => r.id === id)
  if (!candidate) return
  if (!matches.value.some(r => r.id === id)) {
    filter.value = ''
    if (candidate.credits > props.credits) cheap.value = false
    if (country.value) country.value = candidate.parent
  }
  emit('pick', id)
}
watch(countries, list => {
  if (list.length && !list.some(([id]) => id === country.value)) country.value = ''
}, { immediate: true })
const p = computed(() => props.offer?.price)
const titles: Record<string, string> = { coast: 'Coast and ports', transport: 'Transport', production: 'Production',
  services: 'Public services', selfReliance: 'Self-sufficiency', land: 'Land and terrain', administration: 'Administration' }
const types: Record<string, string> = { none: 'No terminal', inland: 'Inland port', landing: 'Small landing', ocean: 'Ocean port' }
</script>

<template>
  <div class="state-columns state-choice">
    <div class="state-list-side">
      <div class="region-filters">
        <label>Country
          <CountryField>
            <select v-model="country" aria-label="Country">
              <option value="">All countries</option>
              <option v-for="[id, label] in countries" :key="id" :value="id">{{ label }}</option>
            </select>
          </CountryField>
        </label>
        <label>Search regions
          <input v-model="filter" type="search" autocomplete="off" placeholder="Region or country" @keydown.enter.prevent="matches[0] && emit('pick', matches[0].id)">
        </label>
      </div>
      <div class="state-row">
        <label class="state-check"><input v-model="cheap" type="checkbox"> Within my balance</label>
        <small>{{ amount(matches.length) }} {{ 'regions' }}</small>
      </div>
      <div ref="choices" class="state-options region-options" aria-label="Available regions">
        <button
          v-for="r in visible" :key="r.id" type="button" class="state-option" :aria-pressed="region === r.id"
          :data-region="r.id" @click="emit('pick', r.id)"
        >
          <span><b>{{ r.name }}</b><small>{{ r.territory }}</small></span><strong>{{ amount(r.credits) }}</strong>
        </button>
        <button v-if="matches.length > visible.length" type="button" class="state-more" @click="maximum += 100">Show more</button>
        <p v-if="!matches.length && !pending" class="state-empty">No regions match these filters.</p>
      </div>
      <small>Player-controlled, reserved and contested regions are excluded.</small>
    </div>
    <div v-if="offer && p" class="state-detail">
      <RegionInset :country="offer.parent" :region="region" :available="available" @pick="fromMap" />
      <p v-if="offer.obstacle" class="state-error">{{ explain(offer.obstacle) }}</p>
      <dl class="state-facts">
        <div><dt>Population</dt><dd>{{ amount(p.residents) }}</dd></div>
        <div><dt>Annual GDP</dt><dd>{{ amount(p.outputUsd) }} {{ 'million USD' }}</dd></div>
        <div><dt>Land area</dt><dd>{{ decimal(p.areaKm2) }} km²</dd></div>
        <div><dt>Coastline</dt><dd>{{ decimal(p.coastKm) }} km</dd></div>
        <div><dt>Port access</dt><dd>{{ types[p.port] }}</dd></div>
        <div><dt>Airport</dt><dd>{{ p.airport ? 'Yes' : 'No' }}</dd></div>
        <div><dt>Food coverage</dt><dd>{{ p.harvestCover == null ? '—' : ratio(p.harvestCover) }}</dd></div>
        <div><dt>Energy coverage</dt><dd>{{ p.energyCover == null ? '—' : ratio(p.energyCover) }}</dd></div>
        <div><dt>Domestic garrison</dt><dd>{{ amount(offer.garrison) }}</dd></div>
        <div><dt>Share of population</dt><dd>{{ ratio(offer.share) }}</dd></div>
      </dl>
      <p v-if="offer.isolated" class="state-note">No independent sea or land exit. Transit through {{ place(offer.parent) }} matters for supplies.</p>
      <details>
        <summary>How the base price is calculated</summary>
        <dl class="state-facts">
          <div><dt>GDP</dt><dd>{{ decimal(p.outputPoints) }}</dd></div>
          <div><dt>Population</dt><dd>{{ decimal(p.populationPoints) }}</dd></div>
          <div><dt>Land area</dt><dd>{{ decimal(p.areaPoints) }}</dd></div>
          <div v-for="(label, key) in titles" :key="key"><dt>{{ label }}</dt><dd>{{ change(p.factors[key] ?? 0) }} %</dd></div>
          <div><dt>Total adjustment</dt><dd>{{ change(p.factors.adjustment ?? 0) }} %</dd></div>
          <div><dt>Base price</dt><dd>{{ amount(p.credits) }}</dd></div>
        </dl>
        <small>{{ t('Prices use the opening economy, round to 25 credits and start at 250. Prague sets the 1,000-credit reference.') }}</small>
      </details>
    </div>
    <p v-else class="state-empty">{{ pending ? 'Loading data…' : 'Select an available region to inspect its territory and price.' }}</p>
  </div>
</template>
