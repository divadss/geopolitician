import { shallowRef, watch } from 'vue'
import { mapAsset } from '../map-assets'

type Projection = { west: number; north: number; cos: number }
export type Area = {
  id: string; d: string; x0: number; x1: number; y0: number; y1: number
  projection?: Projection
}

// Key the request by the source maps alone. A new simulation frame or an
// adjacent district on the same sheet should not cause extra network traffic.
export function useRegionSheets(countries: () => (string | undefined)[]) {
  const sheets = shallowRef(new Map<string, Area[]>())
  watch(() => [...new Set(countries().filter((s): s is string => !!s && /^[\w-]+$/.test(s)))].sort().join(' '),
    async (key, _, cleanup) => {
      const ids = key ? key.split(' ') : []
      const keep = new Map([...sheets.value].filter(([id]) => ids.includes(id)))
      sheets.value = keep
      const stop = new AbortController()
      cleanup(() => stop.abort())
      await Promise.all(ids.filter(id => !keep.has(id)).map(async id => {
        try {
          const response = await fetch(mapAsset('insets/' + id + '.json'), { signal: stop.signal })
          if (!response.ok) return
          const areas: Area[] = await response.json()
          if (!stop.signal.aborted && areas.length) sheets.value = new Map(sheets.value).set(id, areas)
        } catch { /* The full region list remains available without the inset. */ }
      }))
    }, { immediate: true })
  return sheets
}
