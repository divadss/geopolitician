<script setup lang="ts">
import { computed } from 'vue'
import { dated, decimal, tx } from './catalog'
import type { StaffReport } from './model'

const props = defineProps<{ report: StaffReport }>()
const reason = computed(() => {
  switch (props.report.assessment) {
    case 'objective': return tx('The main objective was largely achieved.', 'Hlavní cíl byl z velké části splněn.')
    case 'access': return tx('No ground contact was recorded.', 'Nedošlo k pozemnímu střetu.')
    case 'supply': return tx('Supply shortages persisted.', 'Jednotkám dlouhodobě chyběly zásoby.')
    case 'cohesion': return tx('Repeated withdrawals disrupted operations.', 'Operace narušovaly opakované ústupy.')
    case 'capacity': return tx('Transport or command capacity was strained.', 'Doprava nebo velení byly přetížené.')
    case 'economy': return tx('The economic burden was high.', 'Válka výrazně zatížila hospodářství.')
    case 'support': return tx('Domestic support was weak.', 'Válka měla slabou domácí podporu.')
    case 'stalemate': return tx('The front rarely moved forward.', 'Fronta postupovala jen výjimečně.')
    case 'settlement': return tx('The war ended before the main objective was secured.', 'Válka skončila před dosažením hlavního cíle.')
    default: return ''
  }
})
</script>

<template>
  <details class="staff-brief" :open="report.limited || undefined">
    <summary>{{ tx('General staff', 'Generální štáb') }} · {{ dated(report.on) }}</summary>
    <p v-if="reason">{{ reason }}</p>
    <strong v-if="report.limited">{{ tx('Campaign limit reached', 'Dosažena stanovená mez války') }}</strong>
    <dl>
      <dt>{{ tx('Deaths reported', 'Hlášení padlí') }}</dt><dd>{{ decimal(report.reported) }}</dd>
      <dt>{{ tx('Confirmed by', 'Potvrzeno k') }} {{ dated(report.confirmedOn) }}</dt><dd>{{ decimal(report.confirmed) }}</dd>
      <dt>{{ tx('Peak deployed', 'Nejvyšší nasazení') }}</dt><dd>{{ decimal(report.peakCommitment) }}</dd>
      <dt>{{ tx('Days of combat', 'Dny bojů') }}</dt><dd>{{ report.contactDays }}</dd>
      <dt>{{ tx('Days advancing', 'Dny postupu') }}</dt><dd>{{ report.advances }}</dd>
      <dt>{{ tx('Days in retreat', 'Dny ústupu') }}</dt><dd>{{ report.retreats }}</dd>
      <dt>{{ tx('Days short of supplies', 'Dny nedostatku zásob') }}</dt><dd>{{ report.shortages }}</dd>
      <dt>{{ tx('Days overloaded', 'Dny přetížení') }}</dt><dd>{{ report.overloaded }}</dd>
      <dt>{{ tx('Days without communication', 'Dny bez spojení') }}</dt><dd>{{ report.blackouts }}</dd>
    </dl>
  </details>
</template>

<style scoped>
.staff-brief { margin: .55rem 0; }
summary { cursor: pointer; }
dl { display: grid; grid-template-columns: 1fr auto; gap: .22rem 1rem; margin: .5rem 0; }
dd { margin: 0; text-align: right; font-variant-numeric: tabular-nums; }
</style>
