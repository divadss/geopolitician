<script setup lang="ts">
import CountryField from '../CountryField.vue'
import { computed, nextTick, onMounted, onUnmounted, ref, watch } from 'vue'
import { creditUnit, t } from '../observer/locale'
import { fold, prefs } from '../observer/preferences'
import { localCountry, localRegion } from '../observer/place-names'
import { amount, change, decimal, ratio, place, tx } from './catalog'
import { explain } from './messages'
import type { Offer, Region } from './model'
import RegionInset from './RegionInset.vue'

const props = defineProps<{ regions: Region[]; region: string; selectedCountry?: string; offer?: Offer; credits: number; pending: boolean }>()
const emit = defineEmits<{ pick: [region: string] }>()
const filter = ref('')
const country = ref(props.offer?.parent ?? props.selectedCountry ?? '')
const cheap = ref(false)
const maximum = ref(70)
const byPrice = ref(false)
const directory = computed(() => {
  const names = new Intl.Collator(prefs.language)
  const regions = props.regions.map(r => {
    const territory = localCountry(r.country)
    const name = localRegion(r)
    return { ...r, territory, name, key: fold([r.id, name, r.name, territory, r.country, r.parent].join(' ')) }
  })
  return regions.sort((a, b) => names.compare(a.territory, b.territory) || names.compare(a.name, b.name))
})
const countries = computed(() => [...new Map(directory.value.map(r => [r.parent, r.territory]))])
const words = computed(() => fold(filter.value).split(/\s+/).filter(Boolean))
const filtered = computed(() => {
  const query = words.value
  return directory.value.filter(r => (!country.value || r.parent === country.value) &&
    query.every(word => r.key.includes(word)))
})
const withinBudget = computed(() => filtered.value.filter(r => r.credits <= props.credits))
const selection = computed(() => cheap.value ? withinBudget.value : filtered.value)
const costs = computed(() => [...filtered.value].sort((a, b) => a.credits - b.credits))
const matches = computed(() => {
  if (!byPrice.value) return selection.value
  return cheap.value ? costs.value.slice(0, withinBudget.value.length) : costs.value
})
const minimum = computed(() => costs.value[0]?.credits)
const examples = computed(() => {
  const found = new Set<string>()
  const picks = []
  for (const r of costs.value) {
    if (r.credits !== minimum.value || picks.length === 3) break
    if (!country.value && found.has(r.parent)) continue
    found.add(r.parent)
    picks.push(r)
  }
  return picks
})
function clearFilters() {
  filter.value = ''
  cheap.value = false
  country.value = ''
}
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
watch([filter, country, cheap, byPrice], () => {
  maximum.value = 70
  if (props.region && !matches.value.some(r => r.id === props.region)) emit('pick', '')
  if (choices.value) choices.value.scrollTop = 0
  void nextTick(reveal)
})
function inspect(id: string) {
  emit('pick', id)
  void nextTick(() => choices.value?.querySelector<HTMLElement>('[aria-pressed=true]')?.focus({ preventScroll: true }))
}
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
  <div class="state-columns state-choice region-browser" :class="{ browsing: !region }">
    <div class="state-list-side">
      <div class="region-filters">
        <label><span>Country</span>
          <CountryField>
            <select v-model="country" aria-label="Country">
              <option value="">All countries</option>
              <option v-for="[id, label] in countries" :key="id" :value="id">{{ label }}</option>
            </select>
          </CountryField>
        </label>
        <label><span>Search regions</span>
          <input v-model="filter" type="search" autocomplete="off" aria-label="Search regions" placeholder="Region or country" @keydown.enter.prevent="matches[0] && emit('pick', matches[0].id)">
        </label>
      </div>
      <div class="state-row">
        <label class="state-check"><input v-model="cheap" type="checkbox"> Within my balance</label>
        <button
          type="button" class="state-text price-order" :aria-pressed="byPrice"
          :title="byPrice ? tx('Sort by country and region', 'Řadit podle země a regionu') : tx('Lowest base price first', 'Od nejnižší základní ceny')"
          @click="byPrice = !byPrice"
        >{{ tx('Lowest price', 'Od nejlevnějších') }} <span aria-hidden="true">{{ byPrice ? '↑' : '↕' }}</span></button>
      </div>
      <div class="region-count" aria-live="polite" aria-atomic="true">
        <span>{{ amount(matches.length) }} {{ 'regions' }}</span>
        <span v-if="minimum != null && matches.length">{{ tx('From', 'Od') }} {{ amount(minimum) }} {{ creditUnit(minimum) }}</span>
      </div>
      <div ref="choices" class="state-options region-options" aria-label="Available regions">
        <button
          v-for="r in visible" :key="r.id" type="button" class="state-option" :aria-pressed="region === r.id"
          :data-region="r.id" @click="emit('pick', r.id)"
        >
          <span><b>{{ r.name }}</b><small>{{ r.territory }}</small></span><strong>{{ amount(r.credits) }}</strong>
        </button>
        <button v-if="matches.length > visible.length" type="button" class="state-more" @click="maximum += 100">Show more</button>
        <div v-if="!matches.length && !pending" class="state-empty">
          <p v-if="cheap && filtered.length">{{ tx('All matching regions cost more than your balance.', 'Všechny nalezené regiony stojí víc, než máte na účtu.') }}</p>
          <p v-else>No regions match these filters.</p>
          <button v-if="cheap && filtered.length" type="button" @click="cheap = false">{{ tx('Show all prices', 'Zobrazit všechny ceny') }}</button>
          <button v-else-if="country || filter || cheap" type="button" @click="clearFilters">{{ tx('Clear filters', 'Zrušit filtry') }}</button>
        </div>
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
    <p v-else-if="pending" class="state-empty">Loading data…</p>
    <section v-else-if="minimum == null" class="state-detail region-guide">
      <h3>{{ tx('Find a region', 'Jak najít region') }}</h3>
      <p>{{ tx('Try part of its name or a region code. Clear the country filter to search the entire map.',
               'Zadejte část názvu nebo kód regionu. Pro hledání na celé mapě zrušte omezení na vybraný stát.') }}</p>
    </section>
    <section v-else class="state-detail region-guide">
      <h3>{{ tx('Choose a starting region', 'Vyberte výchozí region') }}</h3>
      <p>{{ tx('Select a region to see the map, resources and founding conditions. You can explore offers without spending credits.',
               'Po výběru uvidíte mapu, zdroje a podmínky vzniku státu. Nabídky si můžete projít bez utrácení kreditů.') }}</p>
      <dl>
        <div><dt>{{ tx('Lowest base price', 'Nejnižší základní cena') }}</dt><dd>{{ amount(minimum) }} {{ creditUnit(minimum) }}</dd></div>
        <div v-if="minimum > credits"><dt>{{ tx('Still needed', 'Ještě chybí') }}</dt><dd>{{ amount(minimum - credits) }} {{ creditUnit(minimum - credits) }}</dd></div>
        <div v-else><dt>{{ tx('Regions within your balance', 'Regiony v rámci zůstatku') }}</dt><dd>{{ amount(withinBudget.length) }}</dd></div>
      </dl>
      <small>{{ tx('The form of government and founding event can increase the final price.',
                   'Konečnou cenu může zvýšit forma vlády a zvolená událost.') }}</small>
      <template v-if="matches.length">
        <h4>{{ tx('Regions at the lowest price', 'Regiony za nejnižší cenu') }}</h4>
        <button v-for="r in examples" :key="r.id" type="button" class="state-option" @click="inspect(r.id)">
          <span><b>{{ r.name }}</b><small>{{ r.territory }}</small></span><strong>{{ amount(r.credits) }} <span aria-hidden="true">›</span></strong>
        </button>
      </template>
    </section>
  </div>
</template>
