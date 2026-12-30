<script setup lang="ts">
import { computed, inject } from 'vue'
import { creditEditor, type Shortcut } from './interventions'
import { metricName } from './metricNames'
import { t } from './observer/locale'

const props = defineProps<Shortcut & { expanded?: boolean; subject?: string }>()
const editor = inject(creditEditor, undefined)
const title = computed(() => [t('Change for credits'), metricName(props.metric), props.subject && t(props.subject)].filter(Boolean).join(' · '))
</script>

<template>
  <button
    v-if="editor?.available.value && (metric !== 'interest' || editor.canSetPolicyRate.value)"
    type="button" class="credit-change" :class="{ expanded }"
    :title="title" :aria-label="title" :data-metric="metric" aria-haspopup="dialog"
    @click.stop="editor.open({ metric, party, partner, target, national })"
  >
    <span aria-hidden="true">±</span><template v-if="expanded">{{ metricName(metric) }}</template>
  </button>
</template>

<style scoped>
button.credit-change {
  display: inline-flex; align-items: center; justify-content: center; vertical-align: middle;
  min-width: 24px; min-height: 24px; padding: 1px 5px; margin-inline-start: 4px; cursor: pointer;
  background: var(--raised); border: 1px solid var(--line); border-radius: 6px; color: var(--text);
  font-size: 12px; line-height: 1.3; font-weight: 500; text-align: left; white-space: normal;
}
.credit-change span { color: var(--gold); font-size: 16px; font-weight: bold }
button.expanded { margin: 0; gap: 6px; justify-content: flex-start; padding: 5px 8px; overflow-wrap: anywhere }
button.credit-change:is(:hover,:focus-visible) { border-color: var(--mint) }
@media (pointer:coarse) { button.credit-change { min-height: 34px; min-width: 34px } }
</style>
