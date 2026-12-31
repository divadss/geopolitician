<script setup lang="ts">
import { computed, onUnmounted, ref, shallowRef, watch } from 'vue'
import { request, type SecurityProfile } from './api'
import { copy } from './folio'
import { numberFormat } from './format'
import { t } from './observer/locale'
import { lossBreakdown, tons } from './strategic'
import { localCountry, localPlace } from './observer/place-names'

type Page = Pick<SecurityProfile, 'strategicHistory' | 'hasOlderIncidents'>
const props = defineProps<{ url: string; items: Page['strategicHistory']; more?: boolean; date: string }>()
const pages = shallowRef<Page[]>([])
const current = computed(() => pages.value.at(-1))
const items = computed(() => current.value?.strategicHistory ?? props.items)
const more = computed(() => current.value ? current.value.hasOlderIncidents : props.more)
const labels = { AirDefense: 'Air defense', Fighters: 'Fighters', MissileDefense: 'Missile defense' } as const
const percent = numberFormat({ style: 'percent', maximumFractionDigits: 1 })
const loading = ref(false)
const failed = ref(false)
let pending: AbortController | undefined

function reset() {
  pending?.abort()
  loading.value = false
  failed.value = false
  pages.value = []
}

watch(() => props.url, reset)
watch(() => props.date, (date, previous) => { if (date < previous) reset() })
onUnmounted(() => pending?.abort())

async function older() {
  const before = items.value.at(-1)?.id
  if (loading.value || !before || !more.value) return
  const controller = new AbortController()
  pending = controller
  loading.value = true
  failed.value = false
  try {
    const page = await request<Page>(props.url + '&before=' + encodeURIComponent(before), { signal: controller.signal })
    if (controller.signal.aborted) return
    if (page.strategicHistory.length) pages.value = [...pages.value, page]
    else failed.value = true
  } catch {
    if (!controller.signal.aborted) failed.value = true
  } finally {
    if (!controller.signal.aborted) loading.value = false
  }
}

function newer() {
  failed.value = false
  pages.value = pages.value.slice(0, -1)
}
</script>

<template>
  <section aria-label="Strategic incidents" :aria-busy="loading">
    <h3>Strategic incidents</h3>
    <div v-if="more || pages.length" class="incident-pages">
      <button v-if="pages.length > 1" type="button" @click="reset">Latest incidents</button>
      <button v-if="pages.length" type="button" :disabled="loading" @click="newer">
        {{ t(pages.length > 1 ? 'Newer incidents' : 'Latest incidents') }}
      </button>
      <button v-if="more" type="button" :disabled="loading" @click="older">Older incidents</button>
    </div>
    <p v-if="failed" role="alert">Could not load older incidents.</p>
    <ul>
      <li v-for="item in items" :key="item.id">
        {{ item.on }} · {{ item.ballistic ? copy('Conventional ballistic missiles', 'Konvenční balistické střely') :
          item.navalMissile ? (item.missileFlight?.reached === 0 ? 'Naval missile intercepted' : 'Conventional naval strike') :
          item.missileFlight?.intercepted ? 'Intercontinental missile intercepted' :
          item.kind === 'NuclearUse' ? 'Nuclear use' : item.airRaid ? 'Air raid' : 'Bombardment' }} ·
        {{ localCountry(item.country) }}<template v-if="item.targetCountryId"> → {{ localCountry(item.targetCountryId) }}</template>
        · {{ item.underway ? t('At sea') : localPlace(item.region) }}
        <template v-if="item.airRaid">
          · {{ item.airRaid.intercepted }} of {{ item.airRaid.committed }} aircraft {{ item.airRaid.engagements ? 'shot down' : 'intercepted' }}
          · {{ item.airRaid.reached }} {{ t(item.underway ? 'passed air defenses' : 'reached the region') }}
        </template>
        <template v-if="item.hits != null"> · {{ t('Confirmed hits') }} {{ item.hits }}</template>
        <div v-if="item.suppliesLost" class="ammo-loss">
          <strong>{{ t('Destroyed ammunition') }} · {{ tons(item.suppliesLost.ammunition) }}</strong>
          <div v-if="item.suppliesLost.rounds">{{ lossBreakdown(item.suppliesLost.rounds) }}</div>
        </div>
        <template v-if="(item.navalMissile || item.ballistic) && item.missileFlight">
          · {{ copy('Intercepted', 'Zachyceno') }} {{ item.missileFlight.intercepted }} / {{ item.missileFlight.committed }}
        </template>
        <template v-else-if="item.missileFlight?.reached"> · Intercontinental missile reached its target</template>
        <details v-if="(item.airRaid?.engagements ?? item.missileFlight?.engagements)?.length">
          <summary>Interception results</summary>
          <ul>
            <li v-for="(row, index) in item.airRaid?.engagements ?? item.missileFlight?.engagements" :key="index">
              {{ item.underway ? t('At sea') : localPlace(row.region) }} ·
              <template v-if="row.shipborne">{{ t('Shipborne') }} · </template>
              {{ t(labels[row.source]) }} · Tech power {{ row.defenseTechPower }} / {{ row.targetTechPower }}
              · {{ percent.format(row.chance) }} chance per attempt · {{ row.shotDown }} of {{ row.attempts }} shot down
            </li>
          </ul>
        </details>
      </li>
    </ul>
  </section>
</template>

<style scoped>
.incident-pages { display: flex; flex-wrap: wrap; gap: .4rem; }
</style>
