<script setup lang="ts">
import { chapters, type Policy } from './model'
import { chapter } from './catalog'

const policy = defineModel<Policy>({ required: true })
</script>

<template>
  <div class="state-fields">
    <label>Minimum cash reserve
      <span class="state-unit"><input v-model.number="policy.reserve" type="number" step="1" min="0" max="20" required><span>%</span></span>
    </label>
    <label>Monthly borrowing cap
      <span class="state-unit"><input v-model.number="policy.borrowing" type="number" step="1" min="0" max="25" required><span>%</span></span>
    </label>
    <label>Spending priority
      <select v-model="policy.priority"><option v-for="c in chapters" :key="c" :value="c">{{ chapter(c) }}</option></select>
    </label>
    <p class="state-help span">Both limits are shares of monthly domestic output. A lower legal or market limit still applies.</p>
    <label>Defence doctrine
      <select v-model="policy.defence">
        <option value="territorial">Territorial defence</option>
        <option value="guard">Guard domestic positions</option>
        <option value="collective">Collective defence</option>
      </select>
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
    <p class="state-help span">{{ policy.defence === 'guard'
      ? 'Defend domestic positions. Command may not open a foreign front on its own.'
      : policy.defence === 'territorial'
        ? 'Repel an invasion. Command may counterattack across the border within the defensive mandate.'
        : 'Defend the country and respond to treaty partners when the constitution permits deployment.' }}</p>
    <label class="span">Authority while away
      <select v-model="policy.scope">
        <option value="advice">Advice only</option>
        <option value="routine">Routine business within the law</option>
        <option value="emergency">Routine business and emergency requests</option>
      </select>
    </label>
    <p class="state-help span">{{ policy.scope === 'advice'
      ? 'Unsigned requests expire. Existing obligations remain in force.'
      : 'Ministers still need the required votes and funds. An offensive war or a constitutional change needs your signature.' }}</p>
  </div>
</template>
