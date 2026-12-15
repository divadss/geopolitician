<script setup lang="ts">
import { computed } from 'vue'
import type { CarrierAirGroup } from './api'
import EquipmentIcon from './EquipmentIcon.vue'
import { dateFormat, numberFormat } from './format'
import { t } from './observer/locale'
import { localPlace } from './observer/place-names'

const props = defineProps<{ groups: CarrierAirGroup[] }>()
const activeGroups = computed(() => props.groups.filter(group => group.aboard || group.flight?.count))
const aboard = computed(() => activeGroups.value.reduce((n, g) => n + g.aboard, 0))
const flying = computed(() => activeGroups.value.reduce((n, g) => n + (g.flight?.count ?? 0), 0))
const num = numberFormat().format
const day = dateFormat({ dateStyle: 'medium', timeZone: 'UTC' }).format
const place = (name: string) => name.startsWith('Sea ') ? t('Sea region ·') + ' ' + name.slice(4) : localPlace(name)
</script>

<template>
  <section v-if="activeGroups.length" class="carrier-aviation" aria-label="Carrier aircraft">
    <header>
      <EquipmentIcon category="Aircraft" :model="null" />
      <strong>Carrier aircraft</strong>
      <span>Fighters · {{ num(aboard + flying) }}</span>
    </header>
    <div class="totals">
      <span v-if="aboard">On board <b>{{ num(aboard) }}</b></span>
      <span v-if="flying">In flight <b>{{ num(flying) }}</b></span>
    </div>
    <div v-for="group in activeGroups" :key="group.ship" class="ship">
      <div>
        <strong>Aircraft carrier {{ group.ship }}</strong>
        <span>{{ place(group.location) }}</span>
      </div>
      <span v-if="group.aboard">On board {{ group.aboard }} / {{ group.fighters }}</span>
      <p v-if="group.flight?.count">
        {{ group.flight.returning ? 'Returning to ship' : 'On patrol' }} · {{ group.flight.count }} · {{ place(group.flight.area) }}
      </p>
      <small v-if="group.lastReturn">
        Completed flights {{ num(group.completedFlights) }} · {{ t('Last return') }} {{ day(new Date(group.lastReturn)) }}
      </small>
    </div>
  </section>
</template>

<style scoped>
.carrier-aviation { margin-block: 12px; padding: 12px; background: var(--raised); border-radius: 9px; font-size: 13px; font-variant-numeric: tabular-nums }
header, .totals, .ship > div { display: flex; flex-wrap: wrap; align-items: center; gap: 4px 10px }
header svg { width: 26px; height: 24px; color: var(--mint) }
header span { margin-inline-start: auto; color: var(--mint) }
.totals { margin-block: 8px; justify-content: space-between }
.totals b { margin-inline-start: 4px; font-size: 17px }
.ship { border-top: 1px solid var(--line); padding-top: 8px; margin-top: 8px; overflow-wrap: anywhere }
.ship > div { justify-content: space-between }
.ship div span, small { color: var(--muted) }
.ship p { margin: 3px 0; color: var(--gold) }
small { display: block }
</style>
