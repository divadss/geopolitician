<script setup lang="ts">
import { numberFormat, periodLabel } from './format'
import { computed, onMounted, onUnmounted, ref, watchEffect } from 'vue'
import type { World } from './api'
import { copy } from './folio'
import { prefs } from './observer/preferences'

const props = defineProps<{ world: World; loadedAt: number; published?: string }>()
const lastPeriod = computed(() => {
  if (props.world.settledMonth) return props.world.settledMonth
  const account = props.world.countries.find(c => c.economyReport)?.economyReport
  if (account) return account.month
  if (!props.published) return
  // Monthly observations are released on the first day of the following month.
  const published = new Date(props.published + 'T00:00:00Z')
  published.setUTCDate(0)
  return published.toISOString()
})
const numbers = numberFormat({ maximumFractionDigits: 1 })
const container = ref<HTMLElement>()
const onScreen = ref(false)
const visibilityObserver = new IntersectionObserver(entries => {
  onScreen.value = entries.at(-1)?.isIntersecting ?? false
})
const visible = ref(!document.hidden)
const now = ref(performance.now())
function visibility() { visible.value = !document.hidden }
onMounted(() => {
  if (container.value) visibilityObserver.observe(container.value)
  document.addEventListener('visibilitychange', visibility)
})
onUnmounted(() => {
  visibilityObserver.disconnect()
  document.removeEventListener('visibilitychange', visibility)
})
const rate = computed(() => props.world.speed === -4 ? 365 / 5760 : props.world.speed)
watchEffect(cleanup => {
  if (!onScreen.value || !visible.value || props.world.paused || props.world.historical) return
  const at = performance.now()
  now.value = at
  const { dayProgress } = props.world
  const speed = rate.value
  if (speed <= 0) return
  // At the day boundary the server must confirm the next date. Nothing
  // changes locally until a new timestamp arrives or the panel reappears.
  const boundary = props.loadedAt + (1 - dayProgress) * 60000 / speed
  if (at >= boundary) return
  const timer = setInterval(() => {
    const current = performance.now()
    now.value = current
    if (current >= boundary) clearInterval(timer)
  }, prefs.saver ? 500 : 100)
  cleanup(() => clearInterval(timer))
})
const progress = computed(() => {
  const state = props.world
  if (state.paused || state.historical) return state.dayProgress
  return Math.min(1, state.dayProgress + Math.max(0, now.value - props.loadedAt) * rate.value / 60000)
})
const day=computed(()=>new Date(props.world.date))
const length=computed(()=>new Date(Date.UTC(day.value.getUTCFullYear(),day.value.getUTCMonth()+1,0)).getUTCDate())
const elapsed=computed(()=>day.value.getUTCDate()-1+progress.value)
const close=computed(()=>{
  const label=copy('Month close','Uzávěrka')+' · '+length.value+'.'
  if(props.world.paused||props.world.historical||rate.value<=0)return label
  const mins=Math.ceil((length.value-elapsed.value)/rate.value)
  return label+' · '+Math.floor(mins/60)+' h '+mins%60+' min'
})
const seconds = computed(() => Math.max(1, Math.ceil((1-progress.value)*60/rate.value)))
</script>
<template>
  <div ref="container" class="clock-secondary">
    <span v-if="!world.paused && !world.historical && world.speed <= 60">
      {{ seconds >= 60 ? Math.floor(seconds / 60) + ' min ' + seconds % 60 : seconds }} s to next day
    </span>
    <span v-else-if="!world.paused && !world.historical">{{ numbers.format(world.achievedSpeed / 60) }} days / s achieved</span>
    <span v-else-if="lastPeriod">Settled · {{ periodLabel(lastPeriod) }}</span>
    <span v-else>Before first close</span>
    <div class="month-progress" :title="close"><progress :aria-label="close" :value="elapsed" :max="length" /><span>{{ close }}</span></div>
    <progress v-if="!world.paused && !world.historical" aria-label="Progress to next simulated day" :value="progress" max="1" />
  </div>
</template>
