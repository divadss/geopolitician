<script setup lang="ts">
import TerritoryIcon from './TerritoryIcon.vue'
import { panels } from './panels'
import { preload, cancelPreload } from './preload'
import { computed, ref, onBeforeUnmount } from 'vue'
import { primary, groups, mainTab, territoryTabLabels } from './territory-tabs'
import type { TerritoryTab } from './territory-tabs'

const props = defineProps<{ active: TerritoryTab; available: TerritoryTab[]; origin?: TerritoryTab }>()
const emit = defineEmits<{ select: [tab: TerritoryTab] }>()

const menu = ref<HTMLDetailsElement>()
const visiblePrimary = computed(() => primary.filter(tab => props.available.includes(tab)))
const visibleGroups = computed(() => groups.map(group => ({
  ...group, tabs: group.tabs.filter(tab => props.available.includes(tab)),
})).filter(group => group.tabs.length))
const activeView = computed(() => mainTab(props.active, props.origin))
const moreActive = computed(() => visibleGroups.value.some(group => group.tabs.some(tab => tab === activeView.value)))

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
  closeMenu(tab !== 'battle' && !primary.includes(tab))
  emit('select', tab)
}

function move(event: KeyboardEvent) {
  const target = event.target as HTMLElement
  const row = target.closest('.territory-menu-panel') ?? target.closest('.territory-navigation')
  if (!row) return
  const buttons = Array.from(row.querySelectorAll<HTMLElement>(':scope > button, :scope > details > summary, :scope > section > button'))
  const index = buttons.indexOf(target)
  if (index < 0) return
  const next = buttons[index + (event.key === 'ArrowRight' ? 1 : -1)]
  if (next) { event.preventDefault(); next.focus() }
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
  <div class="territory-navigation" role="group" aria-label="Territory view" @keydown.esc="escape" @keydown.left="move" @keydown.right="move">
    <button
      v-for="tab in visiblePrimary" :key="tab" type="button" class="territory-tab"
      :aria-pressed="activeView === tab" @pointerenter="warm(tab)" @focus="warm(tab)" @pointerleave="cancelPreload" @blur="cancelPreload" @click="choose(tab)"
    ><TerritoryIcon :name="tab" /><span>{{ territoryTabLabels[tab] }}</span></button>
    <details v-if="visibleGroups.length" ref="menu" class="territory-menu" @focusout="blurMenu">
      <summary aria-label="More sections" class="territory-tab" :class="{ 'has-active-view': moreActive }">
        <TerritoryIcon name="more" /><span>More</span>
      </summary>
      <div class="territory-menu-panel">
        <section v-for="group in visibleGroups" :key="group.name">
          <h3>{{ group.name }}</h3>
          <button
            v-for="tab in group.tabs" :key="tab" type="button"
            :aria-pressed="activeView === tab" @pointerenter="warm(tab)" @focus="warm(tab)" @pointerleave="cancelPreload" @blur="cancelPreload" @click="choose(tab)"
          ><TerritoryIcon :name="tab" /><span>{{ territoryTabLabels[tab] }}</span></button>
        </section>
      </div>
    </details>
  </div>
</template>
