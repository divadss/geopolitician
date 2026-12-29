<script setup lang="ts">
import { computed, inject, ref, watch } from 'vue'
import type { AtlasCountry } from './api'
import { countryPickKey, fieldTitle, selectOption } from './country-select'
import { t } from './observer/locale'
import { displayCountry } from './observer/preferences'
import AtlasGlyph from './observer/AtlasGlyph.vue'

const props = defineProps<{ hovered?: AtlasCountry; error: string }>()
const emit = defineEmits<{ resize: []; home: [] }>()
const picking = inject(countryPickKey)!
const dialog = ref<HTMLDialogElement>()
const warning = ref('')
watch(() => props.hovered, country => { if (country) warning.value = '' })
const caption = computed(() => {
  const select = picking.value
  return select && [fieldTitle(select), select.value && select.selectedOptions[0]?.label].filter(Boolean).join(' · ')
})
watch(picking, select => {
  warning.value = ''
  if (select) dialog.value?.showModal()
  else dialog.value?.close()
  emit('resize')
}, { flush: 'post' })

function match(country: AtlasCountry) {
  const select = picking.value
  if (!select || select.matches(':disabled')) return
  // Use the options as they are at the instant of the click, including disabled groups.
  return Array.from(select.options).find(option => (option.dataset.country ?? option.value) === country.id &&
    !option.hidden && !option.matches(':disabled'))
}
const preview = computed(() => {
  const country = props.hovered
  return country && { name: displayCountry(country), allowed: !!match(country) }
})
function cancel() { picking.value = undefined }
function choose(country?: AtlasCountry) {
  const select = picking.value
  if (!select?.isConnected) { cancel(); return }
  if (!country) {
    warning.value = t("Click inside the country's borders.")
    return
  }
  const option = match(country)
  if (option && selectOption(select, option)) cancel()
  else warning.value = displayCountry(country) + ' · ' + t('This country is unavailable for this field.')
}
defineExpose({ choose })
</script>

<template>
  <!-- Moving the existing canvas into the topmost dialog keeps the source form
       mounted, including its scroll position, validation state and draft. -->
  <Teleport to="body">
    <dialog ref="dialog" class="country-map" aria-labelledby="country-map-title" @cancel.prevent="cancel" @keydown.stop>
      <header v-if="picking">
        <AtlasGlyph name="pin" />
        <div>
          <strong id="country-map-title">{{ t('Select a country on the map') }}</strong>
          <small v-if="caption">{{ caption }}</small>
        </div>
        <button type="button" class="country-world" @click="emit('home')">{{ t('Show world') }}</button>
        <button type="button" class="primary" autofocus @click="cancel">{{ t('Cancel') }}</button>
      </header>
      <div id="country-map-surface" />
      <div v-if="picking" class="country-hint" role="status">
        <span v-if="error || warning" class="country-warning">{{ error || warning }}</span>
        <span v-else-if="!preview">{{ t('Click inside a country to select it.') }}</span>
        <b v-else :class="{ 'country-warning': !preview.allowed }">{{ preview.name }}</b>
      </div>
    </dialog>
  </Teleport>
  <Teleport to="#country-map-surface" :disabled="!picking">
    <slot />
  </Teleport>
</template>

<style>
:root dialog.country-map {
  position: fixed; inset: 0; margin: 0; max-width: none; max-height: none; height: 100dvh;
  width: 100%; padding: 0; border: 0; border-radius: 0; overflow: hidden
}
.country-map[open] { display: flex; flex-direction: column }
.country-map header { display: flex; gap: 12px; align-items: center; padding: 10px 16px; border-bottom: 1px solid var(--line) }
.country-map header svg { color: var(--mint); flex: none }
.country-map header div { flex: 1; min-width: 0 }
.country-map header strong { font: 700 19px/1.2 var(--serif) }
.country-map header small { display: block; color: var(--muted); white-space: nowrap; overflow: hidden; text-overflow: ellipsis }
.country-map header button { min-height: 38px }
#country-map-surface { flex: 1; min-height: 0; position: relative; isolation: isolate }
:root[data-theme=light] #country-map-surface .map-canvas { background: var(--map-water, #aac9d1) }
#country-map-surface .maplibregl-canvas-container { height: 100%; cursor: crosshair }
#country-map-surface :is(.maplibregl-marker,.maplibregl-popup) { display: none }
.country-hint {
  position: absolute; bottom: max(16px, env(safe-area-inset-bottom)); left: 50%; transform: translateX(-50%);
  display: grid; text-align: center; pointer-events: none; max-width: calc(100% - 130px); width: max-content;
  padding: 9px 16px; background: var(--panel); border: 1px solid var(--line); box-shadow: var(--shadow);
  font-size: 14px; border-radius: var(--round)
}
.country-hint b { color: var(--mint) }
.country-hint .country-warning { color: var(--bad) }
@media (max-width: 600px) {
  .country-map header { padding: 6px 8px; gap: 6px }
  .country-map header strong { font-size: 16px }
  .country-map header svg { display: none }
  .country-map header button { padding: 6px 8px; font-size: 13px; min-height: 42px }
  .country-hint { max-width: calc(100% - 88px); padding: 8px 10px }
}
</style>
