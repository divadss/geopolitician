<script setup lang="ts">
import { computed } from 'vue'
import type { LogisticsDepot } from './api'
import { depotRoles, depotStatus } from './logistics'
import { ammunitionTotal, ammunitionTypes, tons } from './strategic'
import { t } from './observer/locale'
import { localTerritory } from './observer/place-names'
import { numberFormat } from './format'
import DepotIcon from './DepotIcon.vue'

const props = defineProps<{ depot: LogisticsDepot }>()
const emit = defineEmits<{ military: [id: string] }>()
const percent = numberFormat({ style: 'percent', maximumFractionDigits: 0 }).format
const count = numberFormat().format
const total = computed(() => ammunitionTotal(props.depot.stock))
const national = computed(() => props.depot.role === 'National')
const noAccess = computed(() => !props.depot.capacity && !total.value && (props.depot.pending || props.depot.abandoned))
</script>

<template>
  <article class="warehouse" :data-role="depot.role">
    <div class="depot-heading">
      <DepotIcon :status="depot.status" />
      <div>
        <strong>{{ t(depotRoles[depot.role]) }} · {{ localTerritory(depot.owner) }}</strong>
        <small>{{ t(depotStatus[depot.status].label) }}<template v-if="depot.building"> · {{ t('Under construction') }}</template></small>
      </div>
    </div>
    <div v-if="!noAccess" class="meter-label">
      <span>{{ t(national ? 'Unassigned' : 'Stock') }}<template v-if="!national && depot.capacity > 0"> / {{ t('Capacity') }}</template></span>
      <b>{{ tons(total) }}<template v-if="!national && depot.capacity > 0"> / {{ tons(depot.capacity) }}</template></b>
    </div>
    <div v-if="!national && depot.capacity > 0" class="fill" aria-hidden="true">
      <i :style="{ width: Math.min(100, 100 * total / depot.capacity) + '%', background: depotStatus[depot.status].color }" />
    </div>
    <small v-if="!national && depot.capacity > 0 && total > depot.capacity + .001" class="excess">
      {{ t('Above storage capacity') }} · {{ tons(total - depot.capacity) }}
    </small>
    <div v-if="!noAccess" class="metrics">
      <span v-if="!national">{{ t('Depot condition') }}<b>{{ percent(depot.condition) }}</b></span>
      <span v-else>{{ t('Stock objective') }}<b>{{ tons(depot.capacity) }}</b></span>
      <span>{{ t(national ? 'Share of stock objective' : 'Supply coverage') }}<b>{{ percent(depot.coverage) }}</b></span>
      <span v-if="depot.shortageDays">{{ t('Days of shortage') }}<b>{{ count(depot.shortageDays) }}</b></span>
    </div>
    <dl v-if="total || depot.incoming || depot.carried || depot.pending || depot.abandoned">
      <template v-for="[key, label] in ammunitionTypes" :key="key">
        <template v-if="depot.stock[key]">
          <dt>{{ t(label) }}</dt><dd>{{ tons(depot.stock[key]) }}</dd>
        </template>
      </template>
      <template v-if="depot.incoming"><dt>{{ t('Incoming ammunition') }}</dt><dd>{{ tons(depot.incoming) }}</dd></template>
      <template v-if="depot.carried"><dt>{{ t('With troops in transit') }}</dt><dd>{{ tons(depot.carried) }}</dd></template>
      <template v-if="depot.pending"><dt>{{ t('Awaiting inspection') }}</dt><dd>{{ tons(depot.pending) }}</dd></template>
      <template v-if="depot.abandoned"><dt>{{ t('Abandoned') }}</dt><dd>{{ tons(depot.abandoned) }}</dd></template>
    </dl>
    <button class="transfer-link" type="button" @click="emit('military', depot.owner)">
      {{ t('Ammunition stocks') }} · {{ localTerritory(depot.owner) }} →
    </button>
  </article>
</template>

<style scoped>
.warehouse { overflow-wrap:anywhere; border-top:1px solid var(--line); padding-top:.45rem; }
.depot-heading,.meter-label { display:flex; gap:.45rem; align-items:center; }
.depot-heading { margin-bottom:.55rem; }
.depot-heading svg { width:27px; height:27px; }
.meter-label { justify-content:space-between; }
.meter-label span,.warehouse small,.metrics span,.warehouse dt { color:var(--muted); }
.warehouse small { display:block; font-size:.75rem; }
.warehouse small.excess { color:var(--bad); font-weight:600; }
.fill { height:5px; background:var(--line); margin:.28rem 0 .58rem; }
.fill i { display:block; height:100%; }
.metrics { display:flex; justify-content:space-between; margin-block:.5rem; gap:.25rem; }
.metrics span { flex:1; font-size:.75rem; display:flex; flex-direction:column; justify-content:space-between; }
.metrics span + span { padding-left:.45rem; border-left:1px solid var(--line); }
.metrics b { color:var(--text); font-size:.86rem; }
.warehouse dl { display:grid; grid-template-columns:1fr auto; gap:.16rem .6rem; padding:.48rem 0 0; border-top:1px solid var(--line); margin:.35rem 0; }
.warehouse dd { text-align:right; font-weight:600; margin:0; }
html[data-theme] .warehouse .transfer-link { color:var(--gold); border:0; background:none; padding:.35rem 0; text-align:left; font-size:.82rem; min-height:32px; }
html[data-theme] .warehouse .transfer-link:hover { text-decoration:underline; }
</style>
