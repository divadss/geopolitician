<script setup lang="ts">
import { computed, ref } from 'vue'
import { t } from './observer/locale'

const props = defineProps<{ dates: string[], formatDate: (date: string) => string }>()
const date = defineModel<string>({ required: true })
const steps = computed(() => [...props.dates].sort())
const current = computed(() => date.value ? steps.value.indexOf(date.value) : steps.value.length)
const preview = ref<number>()
const dragging = ref<number>()
const hint = computed(() => dragging.value ?? preview.value)
const thumb = 12

function label(index: number) {
  const value = steps.value[index]
  return value ? props.formatDate(value) : t('Live view')
}

// Keep the preview local. Only a committed change should request a snapshot.
function hover(event: PointerEvent) {
  if (event.buttons || event.pointerType !== 'mouse') return
  const { left, width } = (event.currentTarget as HTMLInputElement).getBoundingClientRect()
  const fraction = Math.max(0, Math.min(1, (event.clientX - left - thumb / 2) / (width - thumb)))
  preview.value = Math.round(fraction * steps.value.length)
}

function commit(event: Event) {
  date.value = steps.value[(event.target as HTMLInputElement).valueAsNumber] ?? ''
  dragging.value = preview.value = undefined
}
</script>
<template>
  <div class="archive-track" :style="{ '--thumb': thumb + 'px' }">
    <input
      type="range" class="time-track" aria-label="Browse saved dates"
      min="0" :max="steps.length" :value="dragging ?? current" :aria-valuetext="label(dragging ?? current)"
      @pointermove="hover" @pointerdown="preview = undefined" @pointerleave="preview = undefined" @pointercancel="dragging = undefined"
      @pointerup="dragging === current && (dragging = undefined)"
      @input="dragging = ($event.target as HTMLInputElement).valueAsNumber" @change="commit"
    >
    <span
      v-if="hint != null" class="archive-preview" aria-hidden="true"
      :style="{ left: 100 * hint / steps.length + '%' }"
    >
      {{ label(hint) }}
    </span>
  </div>
</template>
