<script setup lang="ts">
import type { DiplomaticContact } from './api'
import { dateFormat, numberFormat } from './format'
import { localTerritory } from './observer/place-names'
import { t } from './observer/locale'

defineProps<{ items: DiplomaticContact[]; privateView?: boolean }>()
const emit = defineEmits<{ trace: [id: string] }>()
const ordered=(item:DiplomaticContact)=>item.experiences.slice().sort((a,b)=>b.on.localeCompare(a.on))
const points = numberFormat({ maximumFractionDigits: 1, signDisplay: 'exceptZero' }).format
const score = numberFormat({ maximumFractionDigits: 1 }).format
const day = dateFormat({ dateStyle: 'medium', timeZone: 'UTC' }).format
</script>

<template>
  <details v-for="item in items" :key="item.partner" class="contact">
    <summary>
      <span class="contact-label">
        <strong>{{ localTerritory(item.partner) }}</strong>
        <span>{{ t('Trust') }} {{ score(item.trust) }} / 100</span>
      </span>
    </summary>
    <p v-if="item.experiences.length">{{ t('Impact still felt today') }}</p>
    <p v-else>{{ day(Date.parse(item.lastContact)) }} · {{ t('Last contact') }}</p>
    <div v-for="entry in ordered(item)" :key="[entry.kind, entry.topic, entry.confidential].join('/')" class="experience">
      <span>{{ t(entry.kind) }}</span>
      <meter min="-100" max="100" :value="entry.effect" :aria-label="t(entry.topic)" style="width:50px" /><strong :class="entry.effect < 0 ? 'negative' : 'positive'">{{ points(entry.effect) }}</strong>
      <small>{{ day(Date.parse(entry.on)) }} · {{ t(entry.topic) }}<template v-if="entry.confidential"> · {{ t('Confidential') }}</template></small>
      <button v-if="entry.eventId && !privateView" type="button" @click="emit('trace', entry.eventId)">{{ t('View record') }}</button>
    </div>
  </details>
</template>

<style scoped>
.contact { border-top: 1px solid var(--line); font-variant-numeric: tabular-nums; min-width: 0 }
.contact summary { cursor: pointer; color: var(--text); padding-block: 9px; line-height: 1.3 }
.contact summary:hover { background: var(--hover) }
.contact-label { display: inline-flex; vertical-align: top; width: calc(100% - 23px); gap: 3px 8px; justify-content: space-between; flex-wrap: wrap }
.contact-label span { color: var(--muted); font-size: .94em; margin-left: auto }
.contact p { color: var(--muted); clear: both; margin: 3px 0 0; font-size: .95em }
.experience { display: grid; grid-template-columns: minmax(0, 1fr) auto; gap: 4px; margin-block: 9px; padding-left: 9px; border-left: 2px solid var(--line) }
.experience strong { text-align: right }
.experience small { color: var(--muted); align-self: center }
.negative { color: var(--bad) }
.positive { color: var(--ok) }
.experience button { font-size: .87em; color: var(--mint); background: transparent; padding: 2px; border: 0; text-decoration: underline; text-underline-offset: 3px }
</style>
