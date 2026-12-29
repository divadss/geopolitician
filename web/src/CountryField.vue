<script setup lang="ts">
import { inject, onBeforeUnmount, ref } from 'vue'
import { countryPickKey } from './country-select'
import { t } from './observer/locale'
import AtlasGlyph from './observer/AtlasGlyph.vue'

const field = ref<HTMLElement>()
const picking = inject(countryPickKey)!
function pick() {
  const select = field.value?.querySelector('select')
  if (select && !select.matches(':disabled')) picking.value = select
}
onBeforeUnmount(() => {
  if (picking.value && field.value?.contains(picking.value)) picking.value = undefined
})
</script>

<template>
  <span ref="field" class="country-field">
    <slot />
    <button
      type="button" class="country-pin" aria-haspopup="dialog"
      :aria-label="t('Select a country on the map')" :title="t('Select a country on the map')" @click.prevent.stop="pick"
    ><AtlasGlyph name="pin" /></button>
  </span>
</template>

<style>
.country-field { display: flex; gap: 4px; width: 100%; min-width: 0; max-width: 100%; align-items: stretch }
:root .country-field > select { min-width: 0; flex: 1 1 auto; width: 0; text-overflow: ellipsis }
:root .country-field > button.country-pin {
  display: inline-grid; place-items: center; flex: none; width: 34px; min-height: 34px; padding: 0;
  color: var(--mint); background: var(--raised); border: 1px solid var(--line); cursor: pointer
}
:root .country-field > button.country-pin:hover { background: var(--hover); border-color: var(--mint) }
:root .country-field:has(> select:disabled) > button.country-pin { display: none }
.masthead .country-field { flex: 1 1 44%; max-width: 268px }
@media (max-width: 740px) {
  .masthead .country-field { max-width: none }
}
@media (pointer: coarse) {
  :root .country-field > button.country-pin { width: 40px; min-height: 40px }
}
</style>
