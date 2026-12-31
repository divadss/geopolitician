<script setup lang="ts">
import { computed, inject, nextTick, onBeforeUnmount, watchEffect } from 'vue'
import { layerFilterKey } from './map-settings'
import { fold } from './observer/preferences'
import { t } from './observer/locale'

const props = defineProps<{
  label: string
  aliases?: string
  modelValue: boolean
  disabled?: boolean
  indeterminate?: boolean
  group?: boolean
}>()
const emit = defineEmits<{ 'update:modelValue': [checked: boolean] }>()
const filter = inject(layerFilterKey)!
const id = Symbol()
const enabled = computed(() => props.modelValue || props.indeterminate)
const text = computed(() => fold([t(props.label), props.label, props.aliases].join(' ')))
const visible = computed(() =>
  (!filter.enabledOnly.value || enabled.value) && filter.words.value.every(word => text.value.includes(word)))
function change(event: Event) {
  const box = event.target as HTMLInputElement
  // Vue can remove an unchecked row before the change event bubbles.
  const restore = filter.enabledOnly.value && !box.checked && box.matches(':focus-visible')
  emit('update:modelValue', box.checked)
  if (restore) void nextTick(() => {
    if (!box.isConnected) filter.focusSearch()
  })
}
watchEffect(() => {
  if (enabled.value && !props.group) filter.enabled.add(id)
  else filter.enabled.delete(id)
  if (visible.value) filter.matching.add(id)
  else filter.matching.delete(id)
})
onBeforeUnmount(() => {
  filter.enabled.delete(id)
  filter.matching.delete(id)
})
</script>

<template>
  <div v-if="visible" class="layer-row" :class="{ 'layer-group': group }">
    <label>
      <input
        type="checkbox" :checked="modelValue" :indeterminate="!!indeterminate" :disabled="disabled"
        @change="change"
      >
      <span>{{ t(label) }}</span>
      <slot name="symbol" />
    </label>
    <slot />
  </div>
</template>
