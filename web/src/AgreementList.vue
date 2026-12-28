<script setup lang="ts">
import type { Agreement } from './api'
import { dateFormat, durationLabel, numberFormat } from './format'
import { t } from './observer/locale'
import { localTerritory } from './observer/place-names'
import { agreementStatus } from './observer/reports'

defineProps<{ items: Agreement[]; privateView?: boolean }>()
const emit = defineEmits<{ trace: [id: string]; inspect: [partner: string] }>()
const amount = numberFormat({ maximumSignificantDigits: 4 }).format
const percent = numberFormat({ style: 'percent', maximumFractionDigits: 1 }).format
const date = dateFormat({ dateStyle: 'medium', timeZone: 'UTC' }).format
const carriers = ['Crude oil', 'Natural gas', 'Coal', 'Refined products', 'Electricity']
function units(topic: string) {
  switch (topic) {
    case 'Energy security': return 'TWh'
    case 'Food security': return t('food units')
    case 'Technology exchange': return t('exchange months')
    default: return t('M USD')
  }
}
function role(file: Agreement) {
  switch (file.topic) {
    case 'Energy security':
    case 'Food security':
    case 'Industrial supplies':
      return t(file.requested ? 'Imports' : 'Exports')
    case 'Development finance':
      return t(file.requested ? 'Recipient' : 'Donor')
    default:
      return t(file.requested ? 'Initiated by us' : 'Initiated by partner')
  }
}
function status(file: Agreement) {
  return file.stage === 'In force' && file.terms?.outcome ? t(file.terms.outcome) : agreementStatus(file.stage)
}
function minimum(topic: string, value: number, months: number) {
  return topic === 'Technology exchange'
    ? durationLabel(Math.ceil(value * months - 1e-9), 'month')
    : amount(value) + ' ' + units(topic)
}
</script>

<template>
  <div class="agreement-list">
    <details
      v-for="file in items" :key="[file.partner, file.topic, file.requested, file.opened].join('/')"
      class="agreement" :class="{
        delayed: file.terms?.delay || ['Repudiation', 'Incomplete', 'Suspended'].includes(file.stage),
        accepted: file.stage === 'In force' || file.stage === 'Completed',
      }"
    >
      <summary>
        <span class="headline">
          <strong>{{ localTerritory(file.partner) }}</strong>
          <span class="state">{{ status(file) }}</span>
          <span class="topic">
            {{ role(file) }} · {{ file.terms?.carrier != null ? t(carriers[file.terms.carrier]!) : t(file.topic) }}
            <template v-if="!file.terms?.signedOn"> · {{ t('Round') }} {{ file.round }}</template>
          </span>
        </span>
      </summary>
      <div class="body">
        <p>{{ t(file.requested ? 'We requested this agreement' : 'Requested by partner') }} · {{ date(Date.parse(file.opened)) }}</p>
        <template v-if="file.terms">
          <div class="line">
            <span>{{ t(file.topic === 'Technology exchange' ? 'Months of joint research' : 'Monthly minimum') }}</span>
            <strong>{{ minimum(file.topic, file.terms.reference * file.offer, file.terms.duration) }}</strong>
          </div>
          <div v-if="file.topic !== 'Technology exchange'" class="line"><span>{{ t('Share of reference volume') }}</span><b>{{ percent(file.offer) }}</b></div>
          <div class="line"><span>{{ t('Agreed term') }}</span><b>{{ durationLabel(file.terms.duration, 'month') }}</b></div>
          <div class="line"><span>{{ t('Terms proposed by') }}</span><b>{{ localTerritory(file.terms.proposedBy) }}</b></div>
          <p>{{ t(file.terms.safeguard) }}</p>
          <p v-if="file.terms.previousOffer" class="earlier">
            {{ t('Previous offer') }} · {{ localTerritory(file.terms.previousOffer.proposedBy) }} · {{ date(Date.parse(file.terms.previousOffer.on)) }}<br>
            {{ minimum(file.topic, file.terms.previousOffer.minimum, file.terms.previousOffer.duration) }}
            · {{ durationLabel(file.terms.previousOffer.duration, 'month') }} · {{ t(file.terms.previousOffer.safeguard) }}
          </p>
          <template v-if="file.terms.signedOn">
            <div class="line"><span>{{ t('Signed') }}</span><b>{{ date(Date.parse(file.terms.signedOn)) }}</b></div>
            <template v-if="file.terms.months > 0">
              <div class="line"><span>{{ t('Months settled') }}</span><b>{{ Math.min(file.terms.months, file.terms.duration) }} / {{ file.terms.duration }}</b></div>
              <div v-if="file.terms.months > file.terms.duration" class="line">
                <span>{{ t('Additional time for arrears') }}</span><b>{{ durationLabel(file.terms.months - file.terms.duration, 'month') }}</b>
              </div>
              <div class="line"><span>{{ t('Credited / due') }}</span>
                <b>{{ amount(file.terms.received) }} / {{ amount(file.terms.due) }} {{ units(file.topic) }}</b>
              </div>
              <meter v-if="file.terms.due > 0" :aria-label="t('Share delivered')" min="0" :max="file.terms.due" :value="file.terms.received" />
              <div class="line"><span>{{ t('Last delivery') }}</span><b>{{ amount(file.terms.lastDelivery) }} {{ units(file.topic) }}</b></div>
              <div v-if="file.terms.delay" class="line state"><span>{{ t('Outstanding amount') }}</span><b>{{ amount(file.terms.due - file.terms.received) }} {{ units(file.topic) }}</b></div>
              <div v-if="file.terms.excused" class="line"><span>{{ t('Instalments reduced') }}</span><b>{{ file.terms.excused }}</b></div>
            </template>
            <p v-else>{{ t('Awaiting the first monthly settlement.') }}</p>
          </template>
          <p v-if="file.terms.amendedOn">{{ date(Date.parse(file.terms.amendedOn)) }} · {{ t('Previous minimum') }} {{ amount(file.terms.originalMinimum!) }} {{ units(file.topic) }}</p>
          <p v-if="file.terms.reviewedOn">{{ date(Date.parse(file.terms.reviewedOn)) }} · {{ t('Agreement reviewed') }}</p>
          <p v-if="file.terms.disclosedOn">{{ date(Date.parse(file.terms.disclosedOn)) }} · {{ t('Confidential talks exposed') }}</p>
        </template>
        <p class="reason">{{ date(Date.parse(file.updated)) }} · {{ t(file.reason) }}</p>
        <div class="links">
          <button v-if="!privateView && file.eventId" type="button" @click="emit('trace', file.eventId)">{{ t('View record') }}</button>
          <button type="button" @click="emit('inspect', file.partner)">{{ t(privateView ? 'Select country' : 'View partner on intelligence map') }} →</button>
        </div>
      </div>
    </details>
  </div>
</template>

<style scoped>
.agreement { border-top: 1px solid var(--line); font-variant-numeric: tabular-nums; min-width: 0; overflow-wrap: anywhere }
.agreement summary { padding-block: 8px; line-height: 1.3; cursor: pointer; color: var(--text) }
.agreement summary:hover { background: var(--hover) }
.headline { display: inline-grid; vertical-align: top; width: calc(100% - 23px); grid-template-columns: minmax(0, 1fr) auto; gap: 2px 6px }
.topic { grid-column: 1/-1; color: var(--muted); font-size: .92em }
.state { color: var(--muted); font-size: .94em; text-align: right }
.accepted .state { color: var(--ok) }
.delayed .state { color: var(--bad) }
.body { margin: 0 0 10px 15px; padding-left: 9px; border-left: 2px solid var(--line); font-size: .95em }
.body .line, .links { display: flex; flex-wrap: wrap; gap: 3px 8px; justify-content: space-between; padding: 3px 0 }
.body .line :is(b,strong) { margin-left: auto; text-align: right; color: inherit; font-weight: 600 }
.body .line strong { color: var(--mint) }
.body p { color: var(--muted); margin: 0; padding-block: 4px; line-height: 1.4 }
.body .earlier { border-block: 1px solid var(--line); padding-block: 7px; margin-block: 4px }
.body .reason { color: var(--text); margin-top: 3px }
meter { width: 100%; height: 9px; display: block; margin-block: 4px }
.links button { font-size: .94em; color: var(--mint); background: transparent; padding: 4px 0; text-align: left; border: 0; text-decoration: underline; text-underline-offset: 3px }
</style>
