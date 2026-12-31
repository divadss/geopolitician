<script setup lang="ts">
import { onMounted, onUnmounted, shallowRef, ref } from 'vue'
import { ApiError, backendPerformance, type BackendPerformance } from './api'
import { t } from './observer/locale'

defineProps<{ revision?:number; scenarios?:{id:string;name:string}[] }>()
const updated = ref<Date>()
const emit = defineEmits<{ back: []; unauthorized: [] }>()
const data = shallowRef<BackendPerformance>()
const failed = ref(false)
const labels: Record<string, string> = {
  'advance': 'Simulation step',
  'archive': 'Archive lookup',
  'encode': 'Save preparation',
  'write': 'Database write',
  'projection': 'World view',
  'patch': 'View changes',
  'rankings': 'Rankings',
  'month.opening': 'Month opening',
  'month.services-food': 'Services and food',
  'month.tourism': 'Tourism',
  'month.trade-power': 'Trade and energy',
  'month.regional-accounts': 'Regional accounts',
  'month.development': 'Development',
  'month.markets': 'Markets',
  'month.society': 'Society',
  'month.politics': 'Politics',
}
let timer: ReturnType<typeof setInterval>
let request: AbortController | undefined
const mib = (bytes: number) => Math.round(bytes / 1048576)

async function refresh() {
  if (document.hidden || request) return
  const controller = new AbortController()
  request = controller
  try {
    data.value = await backendPerformance(controller.signal)
    updated.value = new Date()
    failed.value = false
  } catch (reason) {
    if (controller.signal.aborted) return
    if (reason instanceof ApiError && [401, 403].includes(reason.status)) emit('unauthorized')
    else failed.value = true
  } finally { request = undefined }
}

onMounted(() => {
  void refresh()
  timer = setInterval(refresh, 5000)
  document.addEventListener('visibilitychange', refresh)
})
onUnmounted(() => {
  clearInterval(timer)
  request?.abort()
  document.removeEventListener('visibilitychange', refresh)
})
</script>

<template>
  <section class="server">
    <div class="top">
      <button type="button" @click="emit('back')">← My account</button>
      <span v-if="!failed" class="caption">Updates every 5 seconds</span>
    </div>
    <p v-if="failed" role="alert">Could not refresh server metrics.</p>
    <p v-else-if="!data" role="status">Loading…</p>
    <template v-if="data">
      <dl>
        <div><dt>Last update</dt><dd>{{ updated?.toLocaleTimeString() }}</dd></div>
        <div v-if="revision!=null"><dt>Revision</dt><dd>{{ revision }}</dd></div>
        <div><dt>Live connections</dt><dd>{{ data.connected }}</dd></div>
        <div><dt>Process memory</dt><dd>{{ mib(data.residentBytes) }} MiB</dd></div>
        <div><dt>Managed memory</dt><dd>{{ mib(data.managedBytes) }} MiB</dd></div>
        <div><dt>Failed ticks</dt><dd :class="{ warning: data.failures }">{{ data.failures }}</dd></div>
      </dl>
      <div v-for="world in data.worlds" :key="world.scenarioId" class="row">
        <b>{{ scenarios?.find(s=>s.id===world.scenarioId)?.name ?? world.scenarioId }}</b><time>{{ world.date }}</time>
        <span v-if="world.paused">Paused</span>
        <span v-else>{{ (world.daysPerSecond * 60).toFixed(1) }} / {{ world.speed === -4 ? (365 / 5760).toFixed(3) : world.speed }} {{ t('days per minute') }}</span>
      </div>
      <dl>
        <div><dt>Full views</dt><dd>{{ data.full }}</dd></div>
        <div><dt>Partial updates</dt><dd>{{ data.patches }}</dd></div>
        <div><dt>Unchanged views</dt><dd>{{ data.unchanged }}</dd></div>
        <div><dt>Full GC cycles</dt><dd>{{ data.collections }}</dd></div>
      </dl>
      <p class="caption">Counts since startup · {{ Math.floor(data.uptimeSeconds / 60) }} min</p>
      <table v-if="data.timings.length">
        <caption>Duration in ms · last 128 samples per operation</caption>
        <thead><tr><th>Operation</th><th>Count</th><th>Median</th><th>P95</th></tr></thead>
        <tbody>
          <tr v-for="entry in data.timings" :key="entry.name">
            <th scope="row">{{ t(labels[entry.name] ?? entry.name) }}</th>
            <td>{{ entry.count }}</td><td>{{ entry.median }}</td><td>{{ entry.p95 }}</td>
          </tr>
        </tbody>
      </table>
    </template>
  </section>
</template>

<style scoped>
.server { font-size: 13px; font-variant-numeric: tabular-nums; }
.top, .row { display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: 6px; }
.row { padding: 8px 0; border-top: 1px solid var(--line); }
dl { display: grid; grid-template-columns: repeat(auto-fit, minmax(min(126px, 100%), 1fr)); gap: 8px; margin: 14px 0; }
dl div { padding: 10px; background: var(--raised); border-radius: 6px; }
dt, caption, .caption { color: var(--muted); font-size: 12px; }
dd { font-size: 19px; margin: 5px 0 0; }
.warning { color: var(--bad); }
table { width: 100%; border-collapse: collapse; }
caption { text-align: left; padding: 14px 0 6px; }
td, th { text-align: right; padding: 7px 3px; border-bottom: 1px solid var(--line); }
th:first-child { text-align: left; overflow-wrap: anywhere; }
tbody th { font-weight: normal; }
@media (max-width: 480px) { table { font-size: 12px; } }
</style>
