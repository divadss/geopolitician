<script setup lang="ts">
import { localCountry } from './observer/place-names'
import type { IntelligenceService } from './api'

defineProps<{ service: IntelligenceService; country: string }>()
</script>

<template>
  <details class="security-relation intelligence">
    <summary>
      <strong>Intelligence service</strong>
      <span>{{ service.quality }} / 100</span>
      <span v-if="service.crises.length" class="warn">Diplomatic crisis</span>
      <span v-if="service.reports.length" class="report-count">
        <span>Security alerts</span> · {{ service.reports.length }}
      </span>
    </summary>
    <section v-for="crisis in service.crises" :key="crisis.country + '/' + crisis.partner" class="notice">
      <strong>{{ localCountry(crisis.country) }} → {{ localCountry(crisis.partner) }}</strong>
      <p><span>Diplomatic crisis since</span> {{ crisis.since }}</p>
    </section>
    <p v-if="!service.quality">The service is inactive.</p>
    <template v-else>
      <p>Service quality reflects administrative capacity, education and economic resources.</p>
      <dl>
        <div><dt>Last review</dt><dd>{{ service.reviewedOn }}</dd></div>
        <div><dt>From allies</dt><dd>{{ service.reports.filter(r => r.source !== country).length }}</dd></div>
      </dl>
      <p v-if="!service.reports.length">No current security alerts.</p>
      <p v-else>Confidence describes the report, not the probability of war.</p>
      <section
        v-for="r in service.reports" :key="[r.subject, r.concerned, r.kind].join('/')" class="notice"
      >
        <strong>{{ localCountry(r.subjectName) }}</strong>
        <p v-if="r.kind === 'activity'">Expenses alone do not confirm movement.</p>
        <p v-else-if="r.confirmedOn">Earlier warning followed by military authorization</p>
        <p v-else>Heightened risk of conflict</p>
        <dl>
          <div v-if="r.concerned !== country"><dt>Ally concerned</dt><dd>{{ localCountry(r.concernedName) }}</dd></div>
          <div v-if="r.activityMonth"><dt>Reporting month</dt><dd>{{ r.activityMonth.slice(0, 7) }}</dd></div>
          <div><dt>Reported by</dt><dd>{{ r.source === country ? 'Own service' : localCountry(r.sourceName) }}</dd></div>
          <div v-if="r.treaty"><dt>Shared under</dt><dd>{{ r.treaty }}</dd></div>
          <div><dt>Report confidence</dt><dd>{{ r.confidence }} / 100</dd></div>
          <div v-if="r.firstOn !== r.on"><dt>First report</dt><dd>{{ r.firstOn }}</dd></div>
          <div><dt>Latest report</dt><dd>{{ r.on }}</dd></div>
          <div v-if="r.preparedOn"><dt>Healthcare plans activated</dt><dd>{{ r.preparedOn }}</dd></div>
          <div v-if="r.confirmedOn"><dt>Military action authorized</dt><dd>{{ r.confirmedOn }}</dd></div>
        </dl>
      </section>
    </template>
  </details>
</template>

<style scoped>
.intelligence { overflow-wrap: anywhere; min-width: 0; container-type: inline-size; }
.intelligence summary { line-height: 1.65; }
.intelligence summary > span { display: inline-block; margin-inline-start: .55rem; }
.report-count { font-size: .9em; }
.notice { padding-inline-start: .75rem; border-inline-start: 2px solid var(--line); }
@container (max-width: 285px) {
  .intelligence summary > span { display: block; margin-inline-start: 0; }
  .notice dl > div { flex-wrap: wrap; }
  .notice dd { margin-inline-start: auto; }
}
</style>
