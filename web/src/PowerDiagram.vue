<script setup lang="ts">
import { computed } from 'vue'
import { institutions, points, type ConstitutionalSummary as Summary } from './institutions'
import { t } from './observer/locale'

const props = defineProps<{ summary: Summary }>()
const rows = computed(() => {
  const { actual, legal, trust } = props.summary
  return institutions.map(([key, title]) => ({
    key, title, legal: legal?.[key], actual: actual?.[key], trust: trust?.[key],
  })).sort((a, b) => (b.actual ?? b.legal ?? 0) - (a.actual ?? a.legal ?? 0))
})
</script>

<template>
  <div class="distribution">
    <table :class="{ opening: !summary.actual }" :aria-label="t('Distribution of power')">
      <colgroup><col><col><col v-if="summary.actual"><col v-if="summary.trust"></colgroup>
      <thead>
        <tr>
          <th scope="col">{{ t('Institution') }}</th>
          <th scope="col">{{ t('By law') }}</th>
          <th v-if="summary.actual" scope="col">{{ t('In practice') }}</th>
          <th v-if="summary.trust" scope="col">{{ t('Trust') }}</th>
        </tr>
      </thead>
      <tbody>
        <tr v-for="row in rows" :key="row.key">
          <th scope="row">
            {{ t(row.title) }}
            <span class="track" aria-hidden="true">
              <i v-if="row.actual != null" :style="{width: row.actual + '%'}" />
              <i v-if="!summary.actual" class="opening-power" :style="{width: row.legal + '%'}" />
              <b v-else-if="row.legal" :style="{left: row.legal + '%'}" />
            </span>
          </th>
          <td>{{ points(row.legal) }}</td>
          <td v-if="summary.actual">{{ points(row.actual) }}</td>
          <td v-if="summary.trust">{{ points(row.trust) }}</td>
        </tr>
      </tbody>
    </table>
    <p v-if="summary.actual" class="comparison-note">
      <span class="rule" aria-hidden="true" /> {{ t('By law') }}
      <span class="practice" aria-hidden="true" /> {{ t('In practice') }}
      <br>{{ t('Each distribution shares 100 points. Trust is scored separately for each institution.') }}
    </p>
    <p v-if="!summary.actual" class="comparison-note">{{ t('Actual influence and trust appear after the first monthly review.') }}</p>
  </div>
</template>

<style scoped>
.distribution { min-width: 0; font-variant-numeric: tabular-nums; }
.distribution table { width: 100%; table-layout: fixed; font-size: .79rem; }
.distribution col:first-child { width: 44%; }
.distribution th, .distribution td { overflow-wrap: anywhere; padding: 7px 3px; vertical-align: middle; }
.distribution .opening col:first-child { width: 74%; }
.distribution th:not(:first-child), .distribution td { text-align: right; }
.distribution th:first-child { text-align: left; }
.distribution td:nth-child(2) { color: var(--gold); }
.distribution td:nth-child(3) { color: var(--ok); font-weight: 650; }
.track { display: block; position: relative; margin: 5px 5px 0 0; height: 5px; background: var(--line); }
.track i, .practice { display: block; height: 100%; background: var(--ok); }
.track .opening-power { background: var(--gold); }
.track b, .rule { width: 2px; height: 9px; background: var(--gold); }
.track b { position: absolute; top: -2px; }
.rule, .practice { display: inline-block; vertical-align: middle; }
.practice { width: 16px; height: 5px; margin-left: .85rem; }
</style>
