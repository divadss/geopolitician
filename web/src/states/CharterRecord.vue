<script setup lang="ts">
import { localPlace } from '../observer/place-names'
import { t } from '../observer/locale'
import { formName } from './catalog'
import type { Charter } from './model'

defineProps<{ charter: Charter; form: string }>()
const names: Record<string, string> = {
  unitary: 'Unitary state', federal: 'Federation', confederation: 'Confederation',
  central: 'Central administration', municipal: 'Municipal powers', regional: 'Regional autonomy',
  formal: 'Formal assent', return: 'Return a bill', qualified: 'Veto with a two-thirds override', court: 'Constitutional review',
  equal: 'Equal primogeniture', malePreference: 'Male preference', maleLine: 'Male line',
  family: 'Family council', elective: 'Elective crown', rotation: 'Rotating crown',
  consultative: 'Advisory', binding: 'Binding', none: 'None',
  market: 'Market economy', social: 'Social market economy', mixed: 'Mixed economy',
  state: 'State capitalism', planned: 'Central planning',
  own: 'Prepare a new currency', union: 'Seek a currency union', retain: 'Retain existing rules',
  single: 'One language', multiple: 'Multilingual', secular: 'Secular state', established: 'Established religion',
  open: 'Open diplomacy', neutral: 'Neutrality', alliance: 'Seek an alliance', integration: 'Regional integration',
  voluntary: 'Voluntary', compulsory: 'Conscription',
}
const label = (code: string) => t(names[code] ?? '—')
</script>

<template>
  <dl class="state-facts" data-testid="charter-record">
    <div><dt>Government</dt><dd>{{ formName(form) }}</dd></div>
    <div><dt>Seat of government</dt><dd>{{ charter.capital ? localPlace(charter.capital) : t('Local administrative seat') }}</dd></div>
    <div><dt>Territorial organisation</dt><dd>{{ label(charter.structure) }}</dd></div>
    <div><dt>Local government</dt><dd>{{ label(charter.autonomy) }}</dd></div>
    <div><dt>Chambers</dt><dd>{{ charter.chambers }}</dd></div>
    <div v-if="charter.chambers"><dt>Term in years</dt><dd>{{ charter.years }}</dd></div>
    <div v-if="charter.chambers"><dt>Term limit</dt><dd>{{ charter.terms || t('No term limit') }}</dd></div>
    <div><dt>Head of state</dt><dd>{{ label(charter.assent) }}</dd></div>
    <div v-if="charter.succession"><dt>Royal succession</dt><dd>{{ label(charter.succession) }}</dd></div>
    <div><dt>Referendums</dt><dd>{{ label(charter.ballots) }}</dd></div>
    <div><dt>Economic system</dt><dd>{{ label(charter.economy) }}</dd></div>
    <div><dt>Currency policy</dt><dd>{{ charter.money === 'retain' ? t('Keep the original currency') : label(charter.money) }}</dd></div>
    <div><dt>Official languages</dt><dd>{{ label(charter.languages) }}</dd></div>
    <div><dt>Religion</dt><dd>{{ charter.denomination ? t(charter.denomination) : label(charter.religion) }}</dd></div>
    <div><dt>Foreign policy</dt><dd>{{ label(charter.alignment) }}</dd></div>
    <div><dt>Military service</dt><dd>{{ charter.service === 'mixed' ? t('Mixed service') : label(charter.service) }}</dd></div>
  </dl>
</template>
