<script setup lang="ts">
import { computed } from 'vue'
import { tx } from './catalog'
import type { Cabinet } from './model'

const props = defineProps<{ people: Cabinet['people'] }>()
const chambers = computed(() => {
  const p = props.people
  return (['seats', 'upper'] as const).flatMap(key => {
    const total = p[key]
    if (!total) return []
    const cabinet = p.parties?.reduce((sum, party) => sum + (p.coalition?.includes(party.id) ? party[key] : 0), 0) ?? 0
    const majority = Math.floor(total / 2) + 1
    return [{ key, total, cabinet, majority, margin: cabinet - majority }]
  })
})
</script>

<template>
  <div v-if="people.coalition?.length" class="chamber-charts">
    <div v-for="c in chambers" :key="c.key" class="chamber-summary">
      <svg viewBox="0 0 124 72" fill="none" aria-hidden="true">
        <path
          v-for="r in [34, 44, 54]" :key="r" :d="'M' + (62 - r) + ' 64a' + r + ' ' + r + ' 0 0 1 ' + r*2 + ' 0'"
          stroke="var(--line)" stroke-width="7"
        />
        <path
          v-for="r in [34, 44, 54]" :key="'fg' + r" :d="'M' + (62 - r) + ' 64a' + r + ' ' + r + ' 0 0 1 ' + r*2 + ' 0'"
          stroke="var(--office-blue)" stroke-width="7" pathLength="100" :stroke-dasharray="100 * c.cabinet / c.total + ' 100'"
        />
        <path d="M62 2v38" stroke="var(--text)" stroke-width="1.5" />
        <path d="M22 64H4m116 0h-18M47 61h30" stroke="var(--muted)" stroke-width="2" />
      </svg>
      <div>
        <small>{{ people.upper ? c.key === 'seats' ? 'Lower chamber' : 'Upper chamber' : 'Parliament' }}</small>
        <b>{{ tx('Cabinet parties', 'Vládní strany') }} {{ c.cabinet }} / {{ c.total }}</b>
        <small>{{ tx('Majority', 'Většina') }} {{ c.majority }}
          <span v-if="c.margin < 0"> · {{ tx('Short by', 'Chybí') }} {{ -c.margin }}</span>
        </small>
      </div>
    </div>
  </div>
  <small v-else>{{ tx('Majority', 'Většina') }} · {{ chambers.map(c => c.majority + ' / ' + c.total).join(' · ') }}</small>
</template>

<style scoped>
.chamber-charts { display: flex; flex-wrap: wrap; gap: .75em 1.5em; margin: 14px 0 18px }
.chamber-summary { display: flex; align-items: center; gap: 1em; flex: 1 1 260px }
.chamber-summary svg { width: min(31%, 126px); flex-shrink: 0 }
.chamber-summary b { display: block; margin-block: 4px; font-size: 1.06em }
.chamber-summary span { color: var(--gold); font-weight: 600 }
</style>
