import { watch, type InjectionKey, type Ref } from 'vue'
import type { Scenario } from './api'

// Keep independent views for scenarios that share the same atlas. Older
// installations saved a few switches at the top level, without a scenario.
export function mapSettings(scenario: Ref<Scenario | undefined>, switches: Record<string,Ref<boolean>>) {
  const toggles = Object.entries(switches)
  const defaults = toggles.map(([,flag])=>flag.value)
  let restoring = false
  let id = ''
  const storageKey = () => 'worldsim.map.' + id
  function save() {
    if (!id || restoring) return
    const values = Object.fromEntries(toggles.map(([key,flag])=>[key,flag.value]))
    try { localStorage.setItem(storageKey(), JSON.stringify(values)) } catch { /* session only */ }
  }
  function restore(reset = false) {
    restoring = true
    let values: Record<string,unknown> = {}
    try {
      const raw = localStorage.getItem(storageKey())
      if (!reset && raw) values = JSON.parse(raw) ?? {}
      else if (!reset) {
        for (const [key] of toggles) {
          const old = localStorage.getItem('worldsim.'+key) ?? (key==='showBattles' ? localStorage.getItem('worldsim.showConflicts') : null)
          if (old !== null) values[key] = old === 'true'
        }
      }
    } catch { /* use defaults */ }
    toggles.forEach(([key,flag],i)=>{ flag.value = typeof values[key] === 'boolean' ? values[key] : defaults[i]! })
    restoring = false
    save()
  }
  watch(scenario, current => {
    id = current?.id ?? ''
    if (id) restore()
  }, { flush:'sync' })
  watch(toggles.map(([,flag])=>flag), save)
  return () => restore(true)
}

// The chooser registers only switches that the current scenario provides. A
// parent checkbox (e.g. all bases) is a shortcut, not an extra layer.
export const layerFilterKey: InjectionKey<{
  words: Readonly<Ref<string[]>>
  enabledOnly: Ref<boolean>
  enabled: Set<symbol>
  matching: Set<symbol>
  focusSearch: () => void
}> = Symbol('map-layer-filter')
