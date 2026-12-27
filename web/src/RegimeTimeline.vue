<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { t } from './observer/locale'
import { percentLabel } from './format'
import type { PoliticalReport } from './api'

const props = defineProps<{ history: NonNullable<PoliticalReport['order']>['history'] }>()
const expanded = ref(false)
const transitions = ref(false)
const limit = ref(8)
watch(transitions, () => { limit.value = 8 })
const events = computed(() => {
  if (!expanded.value) return []
  return props.history.map((change, i, entries) => {
    const before = entries[i - 1]
    return {
      ...change, index: i,
      formChange: !!before && before.form !== change.form,
      levelChange: !!before && before.level !== change.level,
      transfer: !!before && before.authority !== change.authority,
    }
  }).filter(event => !transitions.value || event.formChange || event.levelChange || event.transfer)
    .reverse()
})
</script>

<template>
  <details v-if="history.length" class="assembly" @toggle="expanded = ($event.target as HTMLDetailsElement).open">
    <summary>{{ t('Constitutional timeline') }} · {{ history.length }}</summary>
    <template v-if="expanded">
      <label class="filter"><input v-model="transitions" type="checkbox">{{ t('Only changes of form, rights or authority') }}</label>
      <ol :aria-label="t('Constitutional timeline')">
        <li v-for="change in events.slice(0, limit)" :key="change.date + change.index">
          <time :datetime="change.date">{{ t(change.date) }}</time>
          <div>{{ t(change.reason) }}</div>
          <div v-if="change.councilVote && change.councilVote.eligible > 0" class="council-vote">
            <span>{{ t('Regions supporting the agreement') }} {{ change.councilVote.approving }}/{{ change.councilVote.regions }}</span>
            <span>{{ t('Electorate represented by those councils') }} {{ percentLabel(change.councilVote.represented / change.councilVote.eligible) }}</span>
          </div>
          <small>
            <span :class="{changed: change.formChange}">{{ t(change.form) }}</span>
            · <span :class="{changed: change.levelChange}">{{ t(change.level) }}</span>
            <span v-if="change.authority !== change.level" :class="{changed: change.transfer}"> · {{ t(change.authority) }}</span>
          </small>
        </li>
      </ol>
      <p v-if="!events.length" role="status">{{ t('No recorded changes in this period.') }}</p>
      <button v-if="limit < events.length" type="button" @click="limit += 12">{{ t('Earlier decisions') }}</button>
    </template>
  </details>
</template>

<style scoped>
.filter { display: flex; align-items: center; gap: .4rem; min-height: 40px; font-size: .82rem; }
ol { list-style: none; padding: 0; margin: .55rem 0 0 .4rem; }
li { border-inline-start: 1px solid var(--line); padding: 0 .75rem 1rem; position: relative; overflow-wrap: anywhere; }
li::before { content: ''; position: absolute; background: var(--mint); width: 7px; height: 7px; border-radius: 50%; left: -4px; top: .36rem; }
time { color: var(--muted); font-variant-numeric: tabular-nums; font-size: .77rem; }
.council-vote { display: grid; gap: .15rem; margin-block: .3rem; font-size: .82rem; font-variant-numeric: tabular-nums; }
.changed { color: var(--gold); font-weight: 650; }
</style>
