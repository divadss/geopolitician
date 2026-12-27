<script setup lang="ts">
import { computed } from 'vue'
import { equipmentPlate, type EquipmentSymbol } from './equipment-icons'

const props = defineProps<{ kind: EquipmentSymbol; model?: string | null; compact?: boolean }>()
const plate = computed(() => equipmentPlate(props.kind, props.model))
</script>

<template>
  <svg v-if="plate" class="equipment-icon" :class="{ compact }" viewBox="0 0 40 32" aria-hidden="true">
    <path :d="plate.body" fill="var(--ivory)" />
    <path :d="plate.brass" fill="var(--brass)" />
    <path v-if="plate.ink" :d="plate.ink" fill="var(--ink)" fill-rule="evenodd" />
  </svg>
</template>

<style scoped>
.equipment-icon {
  flex: none;
  width: 2.875rem;
  height: 2.375rem;
  padding: 3px;
  background: var(--ink);
  border-radius: var(--round);
  box-shadow: inset 0 0 0 1px color-mix(in srgb, var(--brass) 28%, transparent);
  vertical-align: middle;
}
.equipment-icon.compact {
  width: 2rem;
  height: 1.625rem;
  margin-inline-end: .4rem;
  padding: 2px;
}
@media (max-width: 600px) {
  .equipment-icon:not(.compact) { width: 2.25rem; height: 1.875rem; padding: 2px; }
}
</style>
