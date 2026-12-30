<script setup lang="ts">
import { computed } from 'vue'
import { amount, decimal, tx } from './catalog'
import { nationalOption } from './national'
import type { Defence } from './model'
import OfficeIcon from './OfficeIcon.vue'

const props = defineProps<{ army: Defence }>()
const branches = computed(() => (props.army.branches ?? []).filter(b => b.personnel || b.spent))
const roster = computed(() => branches.value.reduce((sum, b) => sum + (b.personnel ?? 0), 0))
const withSpending = computed(() => branches.value.some(b => b.spent != null))
</script>

<template>
  <div class="force-composition">
    <div v-if="army.service" class="training">
      <div>
        <span>{{ tx('New recruits', 'Nováčci') }}</span><b>{{ amount(army.service.recruits) }}</b>
      </div>
      <OfficeIcon name="arrow" />
      <div>
        <span>{{ tx('In training', 'Ve výcviku') }}</span><b>{{ amount(army.service.training) }}</b>
      </div>
      <OfficeIcon name="arrow" />
      <div>
        <span>{{ tx('Graduates', 'Po výcviku') }}</span><b>{{ amount(army.service.graduates) }}</b>
      </div>
    </div>
    <small v-if="army.service">
      {{ tx('Different intakes each month. Departures from regular service', 'Každá fáze ukazuje jiný nábor. Odchody z pravidelné služby') }}
      · {{ amount(army.service.departures) }}
    </small>
    <template v-if="branches.length">
      <div class="branch-heading">
        <h4>{{ tx('Service branches', 'Složky armády') }}</h4>
        <span v-if="army.readiness != null">{{ tx('Readiness', 'Připravenost') }} <b>{{ decimal(army.readiness) }} / 100</b></span>
      </div>
      <div v-if="roster > 0" class="branch-share" aria-hidden="true">
        <i
          v-for="branch in branches.filter(b => b.personnel)" :key="branch.id" :data-branch="branch.id"
          :style="{ flexGrow: branch.personnel }"
        />
      </div>
      <table class="branch-rows" :aria-label="tx('Personnel and spending by service', 'Personál a výdaje podle složky')">
        <thead>
          <tr>
            <th scope="col">{{ tx('Branch', 'Složka') }}</th>
            <th scope="col">{{ tx('Personnel', 'Personál') }}</th>
            <th v-if="withSpending" scope="col">{{ tx('Last month', 'Minulý měsíc') }}<small>{{ tx('m', 'mil.') }} {{ army.currency }}</small></th>
          </tr>
        </thead>
        <tbody>
          <tr v-for="branch in branches" :key="branch.id">
            <th scope="row"><i :data-branch="branch.id" />{{ nationalOption(branch.id) }}</th>
            <td>{{ branch.personnel == null ? '—' : amount(branch.personnel) }}</td>
            <td v-if="withSpending">{{ branch.spent == null ? '—' : decimal(branch.spent) }}</td>
          </tr>
        </tbody>
      </table>
    </template>
    <dl v-if="army.ceiling != null || army.lastMonthlySpending != null" class="office-ledger">
      <div v-if="army.lastMonthlySpending != null">
        <dt>{{ tx('Defence spending last month', 'Výdaje na obranu za minulý měsíc') }}</dt>
        <dd>{{ decimal(army.lastMonthlySpending) }} {{ 'million' }} {{ army.currency }}</dd>
      </div>
      <div v-if="army.ceiling != null">
        <dt>{{ tx('Regular monthly budget', 'Řádný měsíční rozpočet') }}</dt>
        <dd>{{ decimal(army.ceiling) }} {{ 'million' }} {{ army.currency }}</dd>
      </div>
    </dl>
  </div>
</template>

<style scoped>
.force-composition { margin-block: 1.25em; font-variant-numeric: tabular-nums; container: force / inline-size }
.training { display: grid; align-items: center; grid-template-columns: 1fr auto 1fr auto 1fr; gap: .45em; margin-bottom: .6em; border-block: 1px solid var(--line); padding-block: .8em; color: var(--muted) }
.training > div { display: grid; text-align: center; gap: .27em }
.training span, .branch-heading span { font-size: .9em }
.training b { color: var(--text); font-size: 1.11em }
.branch-heading { display: flex; flex-wrap: wrap; align-items: baseline; justify-content: space-between; gap: .45em; margin-top: 1.5em }
.branch-heading h4 { margin: 0 }
.branch-share { display: flex; gap: 2px; margin-block: .8em; height: .85em }
[data-branch] { background: #808984; flex-basis: 0 }
[data-branch="Land"] { background: #56826d }
[data-branch="Air"] { background: #659fbb }
[data-branch="Navy"] { background: #41639b }
[data-branch="Joint"] { background: #bd8644 }
[data-branch="Strategic"] { background: #966882 }
.branch-rows { width: 100%; font-size: .93em }
.branch-rows i { display: inline-block; width: .68em; height: .68em; margin-right: .55em }
.branch-rows small { display: block }
.branch-rows td, .branch-rows thead th:not(:first-child) { text-align: right }
.branch-rows td { overflow-wrap: normal }
@container force (max-width: 24em) {
  .training { gap: .15em }
  .training span { font-size: .82em }
  .branch-rows :is(th,td) { padding-inline: .12em; white-space: normal }
  .branch-rows thead th { vertical-align: bottom; overflow-wrap: normal }
  .branch-rows td { overflow-wrap: anywhere }
  .branch-rows { font-size: .85em }
  .branch-rows th:nth-child(2) { min-width: 4.7em }
  .branch-rows thead th:last-child { min-width: 5.3em }
  .branch-rows thead th:first-child { width: 36% }
}
</style>
