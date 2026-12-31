<script setup lang="ts">
import { computed, ref } from 'vue'
import { numberFormat } from './format'
import { changeScale, type Change } from './interventions'
import { metricName } from './metricNames'
import { copy } from './folio'
import { prefs } from './observer/preferences'

const props = defineProps<{ changes: Change[]; metric: string }>()
const detailed = ref(false)
const units: Record<string, string> = {
  'os.':'people', 'os./km²':'people/km²', 'mil. USD/rok':'million USD/year', 'míst':'places', 'TWh/měs.':'TWh/month', 'b.':'points',
  'bytů':'dwellings', 'aut/1 000':'cars/1,000', 'j.':'units',
  'mil.':'million', 'mil. USD':'million USD', 'USD/rok':'USD/year', 'bodů':'points',
}
function unit(change: Change) {
  if (change.unit === 'share') return '%'
  if (change.metric === 'rent' || change.metric === 'housePrice') return ''
  return prefs.language === 'en' ? units[change.unit] ?? change.unit.replace(/^mil\. /, 'million ') : change.unit
}
const precise = numberFormat({ maximumSignificantDigits: 12 })
const rows = computed(() => {
  const values = props.changes.map(change => {
    const before = change.before * changeScale(change)
    const after = change.after * changeScale(change)
    // Keep at least three significant digits of the difference even for a tiny purchase.
    const digits = Math.max(0, Math.min(12, 2 - Math.floor(Math.log10(Math.abs(after - before)))))
    const fractionDigits = Number.isInteger(before) && Number.isInteger(after) ? 0 : digits
    let format = detailed.value ? precise : numberFormat({ minimumFractionDigits: fractionDigits, maximumFractionDigits: fractionDigits })
    if (before !== after && format.format(before) === format.format(after))
      format = numberFormat({ maximumSignificantDigits: 17 })
    return {
      metric: change.metric, unit: unit(change),
      before: format.format(before), after: format.format(after),
    }
  })
  const index = values.findIndex(row => row.metric === props.metric)
  if (index > 0) values.unshift(...values.splice(index, 1))
  return values
})
</script>

<template>
  <div v-if="rows.length" class="effects">
    <div class="columns">
      <button type="button" :aria-pressed="detailed" @click="detailed = !detailed">
        {{ copy('More decimals', 'Více desetinných míst') }}
      </button>
      <span>{{ copy('Before', 'Před změnou') }}</span>
      <span>{{ copy('After', 'Po změně') }}</span>
    </div>
    <div v-for="row in rows" :key="row.metric" class="change">
      <div><span>{{ metricName(row.metric) }}</span><small v-if="row.unit"> · {{ row.unit }}</small></div>
      <span>{{ row.before }}</span>
      <b>{{ row.after }}</b>
    </div>
  </div>
</template>

<style scoped>
.effects { container-type:inline-size; min-width:0; font-size:13px; font-variant-numeric:tabular-nums }
.change,.columns { display:grid; grid-template-columns:1.6fr 1fr 1fr; align-items:baseline; gap:3px 8px; text-align:right; padding:7px 0 }
.columns,.change small { color:var(--muted); font-size:12px }
.columns button { justify-self:start; cursor:pointer; font:inherit; border:1px solid var(--line); padding:6px; background:var(--panel); color:var(--text); text-align:left }
.columns button:is([aria-pressed=true],:hover) { border-color:var(--mint); color:var(--mint) }
.change { border-top:1px solid var(--line) }
.change div { text-align:left }
.change b { color:var(--mint) }
@container (max-width: 470px) {
  .columns,.change { grid-template-columns:1fr 1fr; padding:6px 0 }
  .columns button,.change div { grid-column:1 / -1 }
  .columns button { min-height:34px; margin-bottom:5px }
  .columns span:first-of-type,.change > span { text-align:left }
}
</style>
