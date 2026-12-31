<script setup lang="ts">
import { ref } from 'vue'
import { copy } from './folio'

const props = defineProps<{ applied:number }>()
// Returning from a linked terminal can restore an active filter.
const expanded = ref(props.applied > 0)
</script>

<template>
  <div class="route-filters" :class="{ 'route-condensed':!expanded }">
    <div class="route-find">
      <slot name="search" />
      <button type="button" class="route-toggle" :aria-expanded="expanded" @click="expanded=!expanded">
        {{ copy('Filters','Filtry') }}<span v-if="applied"> · {{ applied }}</span>
        <span class="sr-only">{{ copy(' and sorting',' a řazení') }}</span>
      </button>
    </div>
    <slot />
  </div>
</template>

<style scoped>
.route-find { grid-column:1/-1; display:flex; gap:5px }
.route-find :slotted(input) { flex:1 1 0; text-overflow:ellipsis }
.route-toggle { display:none; padding:4px 9px; font-size:14px; min-height:40px; white-space:nowrap }
.route-toggle[aria-expanded=true] { border-color:currentColor; color:var(--blue-ink) }
.route-toggle::after { content:''; display:inline-block; width:6px; height:6px; margin:0 3px 3px 9px; border:solid currentColor; border-width:0 1.5px 1.5px 0; transform:rotate(45deg) }
.route-toggle[aria-expanded=true]::after { transform:rotate(225deg); margin-bottom:0 }
@container (max-width:420px) {
  .route-toggle { display:block }
  .route-condensed :slotted(select) { display:none }
}
@media (max-height:520px) {
  .route-toggle { display:block }
  .route-condensed :slotted(select) { display:none }
}
</style>
