<script setup lang="ts">
import { computed, ref } from 'vue'
import type { DisasterImpact, Region } from './api'
import { dateFormat, numberFormat, percentLabel as pct } from './format'
import { formatMoney } from './money'
import { t } from './observer/locale'
import { localTerritory } from './observer/place-names'
import { tx } from './states/catalog'

const props = defineProps<{ hits: DisasterImpact[]; region?: Region }>()
const emit = defineEmits<{ locate: [metric: 'hazardRisk' | 'hazardImpact'] }>()
const limit = ref(5)
const names: Record<string, string> = {
  quake: 'Earthquake', aftershock: 'Aftershock', tsunami: 'Tsunami', eruption: 'Volcanic eruption',
  ash: 'Volcanic ash', fire: 'Wildfire', smoke: 'Smoke', flood: 'River flood', flash: 'Flash flood',
  thaw: 'Snowmelt flood', breach: 'Dam failure', cyclone: 'Tropical cyclone', surge: 'Storm surge',
  landslide: 'Landslide', heat: 'Heatwave', cold: 'Cold wave', snow: 'Snowstorm', hail: 'Hailstorm',
  tornado: 'Tornado', drought: 'Drought',
}
const date = dateFormat({ dateStyle: 'medium', timeZone: 'UTC' }).format
const num = numberFormat({ maximumFractionDigits: 0 }).format
const incidents = computed(() => new Set(props.hits.map(h => h.incident)).size)
</script>

<template>
  <section class="disasters">
    <header>
      <strong>{{ tx('Natural disasters', 'Živelné pohromy') }}</strong>
      <span>{{ tx('Incidents in five years', 'Události za pět let') }} · {{ num(incidents) }}</span>
    </header>
    <div class="layers">
      <button @click="emit('locate', 'hazardRisk')">
        {{ tx('Exposure map', 'Mapa ohrožení') }} <b v-if="region?.hazardRisk != null">{{ num(region.hazardRisk) }}/100</b>
      </button>
      <button @click="emit('locate', 'hazardImpact')">
        {{ tx('Active impacts', 'Aktuální dopady') }} <b v-if="region?.hazardImpact != null">{{ num(region.hazardImpact) }}/100</b>
      </button>
    </div>
    <p v-if="region?.district?.damage" class="note">
      {{ tx('Awaiting repair', 'Zbývá opravit') }} {{ pct(region.district.damage) }} ·
      {{ tx('Rebuilt this month', 'Obnoveno tento měsíc') }} {{ pct(region.district.rebuilt) }}
    </p>
    <details v-for="h in hits.slice(0, limit)" :key="[h.incident, h.region, h.kind].join('/')">
      <summary>
        <b>{{ t(names[h.kind] ?? h.kind) }}</b>
        <span v-if="!region"> · {{ localTerritory(h.region) }}</span>
        <time :datetime="h.date">{{ date(new Date(h.date)) }}</time>
      </summary>
      <div class="stats">
        <div>{{ tx('Direct deaths', 'Přímé oběti') }}<strong>{{ num(h.deaths) }}</strong></div>
        <div>{{ tx('Injured', 'Zranění') }}<strong>{{ num(h.injured) }}</strong></div>
        <div>{{ tx('Evacuated', 'Evakuovaní') }}<strong>{{ num(h.evacuated) }}</strong></div>
        <div>{{ tx('Lost housing', 'Bez domova') }}<strong>{{ num(h.homeless) }}</strong></div>
        <div>{{ tx('Asset losses', 'Škody na majetku') }}<strong>{{ formatMoney(h.assetsUsd, 'USD', 1) }}</strong></div>
        <div>{{ tx('Water disruption', 'Výpadek dodávek vody') }}<strong>{{ pct(h.waterLoss) }}</strong></div>
      </div>
      <p class="note">
        {{ h.emergency ? tx('National response', 'Celostátní zásah') : tx('Local response', 'Místní zásah') }}
        <span v-if="h.rescuers"> · {{ tx('Military rescuers', 'Vojáci nasazení při záchraně') }} {{ num(h.rescuers) }}</span>
        <span v-if="h.industrialAccident"> · {{ tx('Industrial accident', 'Průmyslová havárie') }}</span>
      </p>
    </details>
    <button v-if="hits.length > limit" @click="limit += 10">{{ tx('Older reports', 'Starší hlášení') }}</button>
  </section>
</template>

<style scoped>
.disasters { margin-block: 1rem; border-block: 1px solid #81939352; padding-block: .8rem; }
header, .layers { display: flex; flex-wrap: wrap; align-items: baseline; gap: .45rem; }
header { justify-content: space-between; }
header span, time { font-size: .82em; opacity: .8; }
.layers { margin-block: .65rem; }
summary { cursor: pointer; padding: .6rem 0; overflow-wrap: anywhere; }
time { white-space: nowrap; margin-inline-start: .55rem; }
details + details { border-top: 1px solid #81939336; }
</style>
