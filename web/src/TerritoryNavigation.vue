<script setup lang="ts">
import { panels } from './panels'
import { preload, cancelPreload } from './preload'
import { computed, ref, onBeforeUnmount } from 'vue'
import { territoryTabLabels } from './territory-tabs'
import type { TerritoryTab } from './territory-tabs'

const props = defineProps<{ active: TerritoryTab; available: TerritoryTab[] }>()
const emit = defineEmits<{ select: [tab: TerritoryTab] }>()

const primary: TerritoryTab[] = ['overview', 'economy', 'politics', 'diplomacy', 'military']
const groups: { name: string; tabs: TerritoryTab[] }[] = [
  { name: 'People and places', tabs: ['profile', 'development', 'services', 'safety'] },
  { name: 'Economy and resources', tabs: ['tax', 'energy', 'food'] },
  { name: 'Transport and travel', tabs: ['transport', 'terminals', 'tourism'] },
]
const menu = ref<HTMLDetailsElement>()
const visiblePrimary = computed(() => primary.filter(tab => props.available.includes(tab)))
const visibleGroups = computed(() => groups.map(group => ({
  ...group, tabs: group.tabs.filter(tab => props.available.includes(tab)),
})).filter(group => group.tabs.length))
const activeView = computed(() => props.active === 'battle' ? 'diplomacy' : props.active)
const moreActive = computed(() => visibleGroups.value.some(group => group.tabs.includes(activeView.value)))

function closeMenu(restoreFocus: boolean) {
  if (!menu.value?.open) return
  menu.value.open = false
  if (restoreFocus) menu.value.querySelector('summary')?.focus()
}

function warm(tab: TerritoryTab) {
  if (tab !== 'tax') preload(panels[tab])
}
onBeforeUnmount(cancelPreload)

function choose(tab: TerritoryTab) {
  cancelPreload()
  closeMenu(!primary.includes(tab))
  emit('select', tab)
}

function blurMenu(event: FocusEvent) {
  if (!(event.relatedTarget instanceof Node) || !menu.value?.contains(event.relatedTarget)) closeMenu(false)
}

function escape(event: KeyboardEvent) {
  if (!menu.value?.open) return
  event.stopPropagation()
  closeMenu(true)
}
</script>

<template>
  <div class="territory-navigation" role="group" aria-label="Territory view" @keydown.esc="escape">
    <button
      v-for="tab in visiblePrimary" :key="tab" type="button" class="territory-tab"
      :aria-pressed="activeView === tab" @pointerenter="warm(tab)" @focus="warm(tab)" @pointerleave="cancelPreload" @blur="cancelPreload" @click="choose(tab)"
    >{{ territoryTabLabels[tab] }}</button>
    <details v-if="visibleGroups.length" ref="menu" class="territory-menu" @focusout="blurMenu">
      <summary aria-label="More sections" class="territory-tab" :class="{ 'has-active-view': moreActive }">
        {{ moreActive ? territoryTabLabels[activeView] : 'More' }} <span aria-hidden="true" class="territory-chevron" />
      </summary>
      <div class="territory-menu-panel">
        <section v-for="group in visibleGroups" :key="group.name">
          <h3>{{ group.name }}</h3>
          <button
            v-for="tab in group.tabs" :key="tab" type="button"
            :aria-pressed="activeView === tab" @pointerenter="warm(tab)" @focus="warm(tab)" @pointerleave="cancelPreload" @blur="cancelPreload" @click="choose(tab)"
          >{{ territoryTabLabels[tab] }}</button>
        </section>
      </div>
    </details>
  </div>
</template>
