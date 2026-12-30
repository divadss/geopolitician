<script setup lang="ts">
import { computed } from 'vue'
import { t } from '../observer/locale'
import { chapters, type Cabinet, type Policy } from './model'
import { chapter, decimal, tx } from './catalog'
import { fiscalSpace } from './transfers'
import OfficeIcon from './OfficeIcon.vue'

const props = defineProps<{ cabinet?: Cabinet }>()
const policy = defineModel<Policy>({ required: true })
const current = computed(() => props.cabinet?.office.policy)
const limits = computed(() => {
  const b = props.cabinet?.finances
  if (b?.output == null || !current.value) return
  const before = fiscalSpace(b, current.value)
  const after = fiscalSpace(b, policy.value)
  return [
    { label: t('Minimum cash reserve'), before: before.reserve, after: after.reserve },
    { label: t('Monthly borrowing cap'), before: before.cap, after: after.cap },
    { label: t('Free cash'), before: before.cash, after: after.cash },
    { label: tx('Available credit', 'Zbývá k čerpání'), before: before.credit, after: after.credit },
  ]
})
const currency = computed(() => props.cabinet?.currency ?? props.cabinet?.state.monetary?.code ?? props.cabinet?.state.partition?.currency)
</script>

<template>
  <div class="policy-settings">
    <fieldset>
      <legend><OfficeIcon name="coins" />{{ tx('Budget rules', 'Pravidla rozpočtu') }}</legend>
      <div class="state-fields">
        <label>Minimum cash reserve
          <span class="state-unit"><input v-model.number="policy.reserve" type="number" step="1" min="0" max="20" required><span>%</span></span>
        </label>
        <label>Monthly borrowing cap
          <span class="state-unit"><input v-model.number="policy.borrowing" type="number" step="1" min="0" max="25" required><span>%</span></span>
        </label>
        <small class="span">Both limits are shares of monthly domestic output. A lower legal or market limit still applies.</small>
        <div v-if="limits" class="span policy-room">
          <small>{{ tx('At the current balance', 'Při současném stavu účtu') }} · {{ t('million') }} {{ currency }}</small>
          <dl class="office-ledger">
            <div v-for="line in limits" :key="line.label">
              <dt>{{ line.label }}</dt>
              <dd>
                <span v-if="line.before != null && line.before !== line.after">{{ decimal(line.before) }} → </span>
                <strong>{{ line.after == null ? '—' : decimal(line.after) }}</strong>
              </dd>
            </div>
          </dl>
        </div>
        <label class="span">Spending priority
          <select v-model="policy.priority"><option v-for="c in chapters" :key="c" :value="c">{{ chapter(c) }}</option></select>
          <small v-if="current && current.priority !== policy.priority">
            {{ tx('Current priority', 'Dosavadní priorita') }} · {{ chapter(current.priority) }}
          </small>
        </label>
      </div>
    </fieldset>
    <fieldset>
      <legend><OfficeIcon name="diplomacy" />{{ tx('Defence and diplomacy', 'Obrana a diplomacie') }}</legend>
      <div class="state-fields">
        <label class="span">Defence doctrine
          <select v-model="policy.defence">
            <option value="territorial">Territorial defence</option>
            <option value="guard">Guard domestic positions</option>
            <option value="collective">Collective defence</option>
          </select>
          <small>{{ policy.defence === 'guard'
            ? 'Defend domestic positions. Command may not open a foreign front on its own.'
            : policy.defence === 'territorial'
              ? 'Repel an invasion. Command may counterattack across the border within the defensive mandate.'
              : 'Defend the country and respond to treaty partners when the constitution permits deployment.' }}</small>
        </label>
        <label>Peace talks
          <select v-model="policy.peace">
            <option value="hold">Maintain current position</option>
            <option value="talks">Refer talks to me</option>
            <option value="ceasefire">Seek a ceasefire</option>
          </select>
        </label>
        <label>Diplomatic priority
          <select v-model="policy.diplomacy">
            <option value="trade">Trade and transit</option>
            <option value="security">Security guarantees</option>
            <option value="cooperation">Cooperation</option>
          </select>
        </label>
      </div>
    </fieldset>
    <fieldset>
      <legend><OfficeIcon name="clock" />{{ tx('When you are away', 'V době nepřítomnosti') }}</legend>
      <div class="state-fields">
        <label class="span">{{ tx('Ministers may handle', 'Co mohou vyřídit ministři') }}
          <select v-model="policy.scope">
            <option value="advice">Advice only</option>
            <option value="routine">Routine business within the law</option>
            <option value="emergency">Routine business and emergency requests</option>
          </select>
          <small>{{ policy.scope === 'advice'
            ? 'Unsigned requests expire. Existing obligations remain in force.'
            : 'Ministers still need the required votes and funds. An offensive war or a constitutional change needs your signature.' }}</small>
        </label>
      </div>
    </fieldset>
  </div>
</template>

<style scoped>
.policy-settings { margin-block: 1.15em }
.policy-settings fieldset + fieldset { margin-top: 1.1em }
.policy-settings legend { padding: 0; display: flex; align-items: center; gap: .55em; font-weight: 650; color: var(--text) }
.policy-settings legend svg { color: var(--gold) }
.policy-settings .state-fields { gap: .75em 1.25em; margin: .7em 0 0 }
.policy-settings small { font-size: .92em }
.policy-room { padding: .65em .9em; background: var(--office-wash) }
.policy-room dl { margin: .25em 0 0; font-size: .95em }
.policy-room .office-ledger > div { padding: .3em 0 }
.policy-room .office-ledger > div:last-child { border-bottom: 0 }
.policy-room span { color: var(--muted); font-weight: 400 }
</style>
