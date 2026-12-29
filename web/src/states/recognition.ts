import { computed, ref, shallowRef, watch, type Ref } from 'vue'
import type { World } from '../api'
import type { Theme } from '../observer/atlas'
import { t } from '../observer/locale'
import { prefs } from '../observer/preferences'
import { stateApi, type Position, type State } from './model'

export type RecognitionMap = {
  stateId: string; name: string; reviewed: string; positions: Position[]
  basis: (key: string) => string
  opening?: { on: string; positions: Map<string, boolean> }
}

export function useRecognition(world: Ref<World | undefined>, liveWorld: () => string | undefined) {
  const view = shallowRef<RecognitionMap>()
  const failed = ref(false)
  const attempt = ref(0)
  const reviewed = computed(() => view.value && world.value?.recognitionReviews?.[view.value.stateId])
  const identity = computed(() => {
    const id = view.value?.stateId
    return id && world.value?.constitution?.order?.governments.find(g => g.id === id)
  })
  const ended = computed(() => {
    const state = identity.value
    return state && state.status === 'Dissolved' && world.value && state.since <= world.value.date ? state.since : undefined
  })
  // A moderated name can change between diplomatic reviews.
  const name = computed(() => {
    const state = identity.value
    return state ? state.name : view.value?.name
  })
  // Only a switch by a government present on both dates is a reversal.
  // Joining or leaving the set of governments changes the totals separately.
  const changes = computed(() => {
    const current = view.value, original = current?.opening?.positions
    return current && original && !ended.value ? current.positions.filter(p => original.get(p.country) === !p.recognition) : []
  })

  // Neither ordinary dates nor unrelated changes in the world should cause
  // a profile request. An archived map always retains its own snapshot.
  watch([view, reviewed, () => view.value && !ended.value && liveWorld(), attempt], async ([current, on, id], _, cleanup) => {
    failed.value = false
    if (!current || !on || !id || on <= current.reviewed) return
    const controller = new AbortController()
    cleanup(() => controller.abort())
    try {
      const state = await stateApi<State>(id, 'public/' + encodeURIComponent(current.stateId), undefined, controller.signal)
      if (controller.signal.aborted) return
      if (state.id !== current.stateId || state.diplomacy.reviewed !== on) {
        failed.value = true
        return
      }
      const opening = current.opening ?? {
        on: current.reviewed, positions: new Map(current.positions.map(p => [p.country, p.recognition])),
      }
      view.value = { ...current, name: state.name, reviewed: on, positions: state.diplomacy.positions, opening }
    } catch {
      if (!controller.signal.aborted) failed.value = true
    }
  })

  const theme = computed<Theme | undefined>(() => {
    const current = view.value
    if (!current || ended.value) return
    const title = name.value ?? current.name
    const values = new Map<string, number>([[current.stateId, 2]])
    const display = new Map<string, string>([[current.stateId, title]])
    const no = t('No recognition'), yes = t('Recognised')
    let total = 0
    for (const p of current.positions) {
      if (p.recognition) total++
      values.set(p.country, p.recognition ? 1 : 0)
      display.set(p.country, (p.recognition ? yes : no) + ' · ' + current.basis(p.basis))
    }
    const legend = [no + ' ' + (current.positions.length - total), yes + ' ' + total, title]
    return { label: t('Recognition'), legend, values, display, bounds: [1, 2],
      colors: prefs.contrast ? ['#87391e', '#41acd8', '#ffcf33'] : ['#985e58', '#3f8977', '#f1b94c'] }
  })
  return { view, name, theme, changes, ended, failed, retry: () => { attempt.value++ } }
}
