<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import {copy} from './folio'
import { t } from './observer/locale'

const props = defineProps<{ loaded?:string; dates: string[], formatDate: (date: string) => string }>()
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

const replay=ref(false)
function toggle(){
  if(!replay.value && (current.value<0||current.value>=steps.value.length-1))date.value=steps.value[0]??''
  replay.value=!replay.value
}
watch([date,()=>props.loaded,replay],([day,loaded,playing],_,clean)=>{
  if(!playing)return
  if(!day||current.value<0||current.value>=steps.value.length-1){replay.value=false;return}
  if(day!==loaded)return
  const timer=setTimeout(()=>{if(!document.hidden)date.value=steps.value[current.value+1]??'';else replay.value=false},2000)
  clean(()=>clearTimeout(timer))
})
function commit(event: Event) {
  replay.value=false
  date.value = steps.value[(event.target as HTMLInputElement).valueAsNumber] ?? ''
  dragging.value = preview.value = undefined
}
</script>
<template>
  <button v-if="steps.length>1" type="button" class="play-archive" :aria-pressed="replay" :title="copy('Replay saved maps','Přehrát uložené mapy')" :aria-label="copy('Replay saved maps','Přehrát uložené mapy')" @click="toggle">{{ replay?'■':'▷' }}</button>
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
