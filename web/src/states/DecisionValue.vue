<script setup lang="ts">
import { computed } from 'vue'
import { change, decimal, tx } from './catalog'

const props = defineProps<{
  label: string
  min: number
  max: number
  current?: number
  standing?: number
  level?: boolean
  testId?: string
}>()
const value = defineModel<number>({ required: true })
const unit = computed(() => props.level ? '' : ' %')
const valid = computed(() => Number.isInteger(value.value) && value.value >= props.min && value.value <= props.max)
const delta = computed(() => props.current == null ? null : value.value - props.current)
const limits = computed(() => props.min + '–' + props.max + unit.value)
</script>

<template>
  <div class="decision-value">
    <div v-if="current != null || standing != null" class="decision-baseline">
      <span v-if="current != null">{{ tx('Current', 'Nyní') }} <b>{{ decimal(current) }}{{ unit }}</b></span>
      <span v-if="standing != null">{{ tx('Government target', 'Pokyn vlády') }} <b>{{ standing }}{{ unit }}</b></span>
      <span v-if="valid && delta != null" class="value-difference">
        <template v-if="Math.abs(delta) < .005">{{ tx('Unchanged', 'Beze změny') }}</template>
        <template v-else>{{ tx('Difference', 'Rozdíl') }} <b>{{ change(delta) }}{{ level ? '' : tx(' pp', ' p. b.') }}</b></template>
      </span>
    </div>
    <div class="decision-field">
      <label>{{ label }} ({{ limits }})
        <input v-model.number="value" type="number" :min="min" :max="max" step="1" :data-testid="testId" required :aria-invalid="!valid">
      </label>
      <input
        v-if="max > min" v-model.number="value" type="range" :min="min" :max="max" step="1"
        :aria-label="label" :aria-valuetext="valid ? value + unit : undefined"
      >
    </div>
    <small v-if="!valid" class="state-negative">{{ tx('Enter a whole number in the range', 'Zadejte celé číslo v rozsahu') }} {{ limits }}.</small>
  </div>
</template>

<style scoped>
.decision-baseline {
  display: flex; flex-wrap: wrap; gap: .45em 1.5em; padding-block: .7em; margin-bottom: .85em;
  border-block: 1px solid var(--line); font-size: .95em; color: var(--muted);
}
.decision-baseline b { color: var(--text); white-space: nowrap; margin-inline-start: .25em }
.value-difference { margin-inline-start: auto }
.decision-field {
  display: grid; grid-template-columns: minmax(0, 1fr) 6.25em; column-gap: 1.15em; align-items: center;
}
.decision-value .decision-field label { display: contents }
.decision-field input[type=number] { grid-column: 2; grid-row: 1 / span 2; min-width: 0; width: 100%; text-align: right }
.decision-field input[type=range] {
  grid-column: 1; grid-row: 2; appearance: auto; margin: 0; padding: 0; cursor: pointer; min-width: 0;
  accent-color: var(--office-blue); background: transparent; width: 100%; border: 0;
}
</style>
