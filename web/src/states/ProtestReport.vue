<script setup lang="ts">
import { computed } from 'vue'
import { amount, dated, place, tx } from './catalog'
import type { PublicOrder } from './model'
import { nationalOption } from './national'

const props = defineProps<{ order: PublicOrder }>()
const report = computed(() => props.order.last)
const regions = computed(() => (report.value?.impacts ?? []).slice().sort((a, b) => b.intensity - a.intensity))
const total = (key: 'arrests' | 'injuries' | 'deaths') => amount(regions.value.reduce((sum, r) => sum + r[key], 0))
</script>

<template>
  <div class="state-note unrest">
    <div class="figures">
      <span>{{ tx('Protest pressure', 'Síla protestů') }} <b>{{ Math.round(order.protest) }}/100</b></span>
      <span>{{ tx('Radicalisation', 'Radikalizace') }} <b>{{ Math.round(order.radicalization) }}/100</b></span>
      <span>{{ tx('Memory of repression', 'Paměť represí') }} <b>{{ Math.round(order.memory) }}/100</b></span>
      <span>{{ tx('In custody', 'Ve vazbě') }} <b>{{ amount(order.detained) }}</b></span>
    </div>
    <p v-if="order.curfews?.length">{{ tx('Curfew in force', 'Platí zákaz vycházení') }} · {{ order.curfews.map(id => place(id)).join(', ') }}</p>
    <p v-if="order.sanctioned">{{ tx('Foreign investment sanctions in force', 'Platí sankce na zahraniční investice') }}</p>
    <template v-if="report">
      <b>{{ dated(report.on) }} · {{ nationalOption(report.response) }}</b>
      <small>{{ report.local ? tx('Regional unrest', 'Regionální nepokoje') : tx('National protests', 'Celostátní protesty') }}
        · {{ report.settled ? tx('Tension eased', 'Napětí polevilo') : tx('Unresolved', 'Bez uklidnění') }}</small>
      <small v-if="report.constraint">{{ nationalOption(report.constraint) }}</small>
      <small>{{ tx('Arrests', 'Zatčeno') }} {{ total('arrests') }} · {{ tx('Injuries', 'Zraněno') }} {{ total('injuries') }} · {{ tx('Deaths', 'Zemřelo') }} {{ total('deaths') }}</small>
      <details>
        <summary>{{ tx('Affected regions', 'Zasažené regiony') }} ({{ regions.length }})</summary>
        <div v-for="r in regions" :key="r.region">
          {{ place(r.region) }} · {{ tx('Intensity', 'Intenzita') }} {{ Math.round(100 * r.intensity) }}/100
          <small v-if="r.curfew">{{ tx('Curfew imposed', 'Vyhlášen zákaz vycházení') }}</small>
          <small v-if="r.arrests + r.injuries + r.deaths">
            {{ tx('Arrests', 'Zatčeno') }} {{ amount(r.arrests) }} · {{ tx('Injuries', 'Zraněno') }} {{ amount(r.injuries) }} · {{ tx('Deaths', 'Zemřelo') }} {{ amount(r.deaths) }}
          </small>
        </div>
      </details>
    </template>
  </div>
</template>

<style scoped>
.unrest { display: grid; gap: .4rem; overflow-wrap: anywhere; }
.figures { display: grid; grid-template-columns: repeat(auto-fit, minmax(min(100%, 11rem), 1fr)); gap: .25rem .9rem; }
.figures span { display: flex; justify-content: space-between; gap: .4rem; font-variant-numeric: tabular-nums; }
details { max-height: 15rem; overflow: auto; }
summary { cursor: pointer; }
details div { padding-block: .35rem; }
</style>
