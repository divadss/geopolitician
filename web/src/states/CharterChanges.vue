<script setup lang="ts">
import { t } from '../observer/locale'
import { amount } from './catalog'
import type { Article } from './model'

defineProps<{ articles: Article[] }>()
const effects: Record<string, string> = {
  longer: 'The regular electoral term is longer. The first election keeps its original date.',
  assembly: 'The term applies to the elected chamber. Succession still follows the royal law.',
  limited: 'After the last term you cannot stand for this office again.',
  unlimited: 'You may stand for re-election without a term limit.',
  upper: 'Both chambers must approve ordinary laws. Confidence stays with the lower house.',
  defer: 'You can return a fiscal bill once. Each chamber can pass it again by an absolute majority.',
  qualified: 'You can return a fiscal bill once. Overriding your veto takes two thirds of each chamber.',
  separate: 'The head of state can return legislation. This power belongs to a different office.',
  judicial: 'The court can block a constitutional reform that curtails civil liberties.',
  referendum: 'Changing the constitution also requires approval in a referendum.',
  advisory: 'Constitutional reform no longer requires a binding referendum.',
  regional: 'Constitutional changes also need the support of regional governments.',
}
</script>

<template>
  <div v-if="articles.length" class="charter-changes" aria-live="polite">
    <h4>Changes to your powers</h4>
    <div v-for="a in articles" :key="a.field" class="state-row">
      <span>{{ t(effects[a.effect] ?? a.effect) }}</span>
      <b v-if="a.premium">+{{ amount(a.premium) }}</b>
      <small v-else>No surcharge</small>
    </div>
  </div>
</template>

<style scoped>
.charter-changes { margin-block: 10px }
.charter-changes .state-row { border-top: 1px solid var(--line); padding-block: 6px; font-size: .88rem }
.charter-changes span { flex: 1 1 180px }
.charter-changes small, .charter-changes b { white-space: nowrap; font-variant-numeric: tabular-nums }
</style>
