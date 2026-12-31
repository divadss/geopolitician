<script setup lang="ts">
import AtlasGlyph from './observer/AtlasGlyph.vue'
import {t} from './observer/locale'
import { nextTick, onBeforeUnmount, ref, shallowRef } from 'vue'
import { cancelPreload, preload } from './preload'
import type { Country, WorldEvent, WorldRecord } from './api'
import type { Indicator } from './rankings'

const props = defineProps<{ worldId: string; dates?:string[]; selected?: string; countries: Country[]; snapshot: string; period: string; records?: WorldRecord[] | null }>()
const emit = defineEmits<{ snapshot:[date:string]; open: [entry: WorldEvent]; inspect: [id: string]; map: [key: Indicator] }>()
const load = () => import('./JournalPanel.vue')
type Panel = Awaited<ReturnType<typeof load>>['default']
type Actions = InstanceType<Panel>
const panel = shallowRef<Panel>()
const journal = ref<Actions>()
const failed = ref(false)
let request = 0

async function run(action: (target: Actions) => void) {
  const current = ++request
  cancelPreload()
  failed.value = false
  try {
    if (!panel.value) {
      const module = await load()
      if (current !== request) return
      panel.value = module.default
    }
    await nextTick()
    if (current === request && journal.value) action(journal.value)
  } catch {
    if (current === request) failed.value = true
  }
}
function show(tab: Parameters<Actions['show']>[0]) { void run(j => j.show(tab)) }
function ranks(target: Parameters<Actions['ranks']>[0]) { void run(j => j.ranks(target)) }
function trend(key: Indicator) { void run(j => j.trend(key)) }
function chainOf(id: string) { void run(j => j.chainOf(id)) }
defineExpose({ show, ranks, trend, chainOf })
onBeforeUnmount(() => { request++; cancelPreload() })
</script>

<template>
  <button aria-haspopup="dialog" @pointerenter="preload(load)" @focus="preload(load)" @pointerleave="cancelPreload" @blur="cancelPreload" @click="show('news')"><AtlasGlyph name="journal" />{{ t('Journal') }}</button>
  <button aria-haspopup="dialog" @pointerenter="preload(load)" @focus="preload(load)" @pointerleave="cancelPreload" @blur="cancelPreload" @click="show('ranks')"><AtlasGlyph name="rankings" />{{ t('Rankings') }}</button>
  <span v-if="failed" role="alert">This record is unavailable.</span>
  <component :is="panel" v-if="panel" ref="journal" v-bind="props" @snapshot="emit('snapshot',$event)" @open="emit('open',$event)" @inspect="emit('inspect',$event)" @map="emit('map',$event)" />
</template>
