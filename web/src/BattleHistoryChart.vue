<script setup lang="ts">
import { dateFormat } from './format'
import { computed, onMounted, onBeforeUnmount, ref, watch } from 'vue'
import type { BattleTimelineEntry } from './api'

const props = defineProps<{ days: BattleTimelineEntry[]; selected: string }>()
const emit = defineEmits<{ day: [date: string] }>()
const canvas = ref<HTMLCanvasElement>()
const days = computed(() => [...props.days].reverse())
const dayLength = 86_400_000
const margin = { left: 36, right: 12, top: 10, bottom: 23 }
const dateLabel = dateFormat({ day: 'numeric', month: 'short', timeZone: 'UTC' })
let observer: ResizeObserver | undefined
let bounds: DOMRectReadOnly | undefined
let frame = 0
function scheduleDraw() {
  if (frame) return
  frame = requestAnimationFrame(() => { frame = 0; draw() })
}

function range() {
  const first = days.value[0]
  const last = days.value.at(-1)
  if (!first || !last) return null
  const start = Date.parse(first.date)
  return { start, length: Math.max(dayLength, Date.parse(last.date) - start), first, last }
}

function draw() {
  const element = canvas.value
  const period = range()
  if (!element || !period || !bounds) return
  const { width, height } = bounds
  if (width <= margin.left + margin.right || height <= margin.top + margin.bottom) return
  const scale = window.devicePixelRatio || 1
  const pixels = Math.round(width * scale), rows = Math.round(height * scale)
  if (element.width !== pixels) element.width = pixels
  if (element.height !== rows) element.height = rows
  const context = element.getContext('2d')
  if (!context) return
  context.setTransform(scale, 0, 0, scale, 0, 0)
  context.clearRect(0, 0, width, height)
  const x = (date: string) => margin.left + (Date.parse(date) - period.start) / period.length * (width - margin.left - margin.right)
  const bottom = height - margin.bottom
  const y = (score: number) => margin.top + (100 - score) / 200 * (bottom - margin.top)
  const halfDay = (width - margin.left - margin.right) * dayLength / period.length / 2
  context.lineWidth = 1
  context.textAlign = 'start'
  context.font = '11px system-ui'
  context.textBaseline = 'middle'
  context.fillStyle = '#294958'
  for (const day of days.value) {
    if (day.status !== 'Ceasefire' && day.status !== 'Suspended') continue
    const left = Math.max(margin.left, x(day.date) - halfDay)
    const right = Math.min(width - margin.right, x(day.date) + halfDay)
    context.fillRect(left, margin.top, right - left, bottom - margin.top)
  }
  for (const value of [100, 0, -100]) {
    const line = y(value)
    context.strokeStyle = value === 0 ? '#75828a' : '#40525e'
    context.beginPath()
    context.moveTo(margin.left, line)
    context.lineTo(width - margin.right, line)
    context.stroke()
    context.fillStyle = '#c9d6d9'
    context.fillText(String(value), 2, line)
  }
  context.strokeStyle = '#edca87'
  context.lineWidth = 2
  context.beginPath()
  days.value.forEach((day, index) => {
    if (index === 0) context.moveTo(x(day.date), y(day.score))
    else context.lineTo(x(day.date), y(day.score))
  })
  context.stroke()
  const selected = days.value.find(day => day.date === props.selected) ?? period.last
  context.fillStyle = '#edca87'
  context.beginPath()
  context.arc(x(selected.date), y(selected.score), 4, 0, 2 * Math.PI)
  context.fill()
  context.fillStyle = '#c9d6d9'
  context.fillText(dateLabel.format(new Date(period.first.date)), margin.left, height - 9)
  if (period.first !== period.last) {
    context.textAlign = 'right'
    context.fillText(dateLabel.format(new Date(period.last.date)), width - margin.right, height - 9)
  }
}

function showNearest(event: MouseEvent) {
  const period = range()
  if (!bounds || !period) return
  const width = bounds.width - margin.left - margin.right
  const target = period.start + (event.offsetX - margin.left) / Math.max(1, width) * period.length
  const nearest = days.value.reduce((closest, day) =>
    Math.abs(Date.parse(day.date) - target) < Math.abs(Date.parse(closest.date) - target) ? day : closest, period.first)
  emit('day', nearest.date)
}

onMounted(() => {
  if (!canvas.value) return
  observer = new ResizeObserver(([entry]) => {
    bounds = entry?.contentRect
    scheduleDraw()
  })
  observer.observe(canvas.value)
})
watch([() => props.days, () => props.selected], scheduleDraw)
onBeforeUnmount(() => {
  cancelAnimationFrame(frame)
  observer?.disconnect()
})
</script>

<template>
  <figure class="battle-trend">
    <canvas ref="canvas" role="img" aria-label="Daily balance from −100 to +100. The table gives the same history." @click="showNearest" />
    <figcaption>Battle balance · shaded days show a ceasefire or suspension</figcaption>
  </figure>
</template>
