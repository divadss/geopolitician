import type { Country, EconomicSample, Region, World } from './api'

type Rows<T> = {
  length: number; tail: number; items: Record<number, T>
  order?: number[]
  spans?: [number, number, number][]
  fields?: Record<number, { set: Partial<T>; remove?: (keyof T)[]
    regions?: Rows<Region>; series?: { offset: number; samples: EconomicSample[] } }>
}
type Patch = {
  patch: string
  changes: Partial<World>
  rows: { [K in 'countries' | 'militaryMarkers' | 'journeys']?: Rows<World[K][number]> }
}
export interface Frame { token: string; url: string; world: World }
export interface OverviewUpdate {
  previous: string; token: string; progress: number; speed: number; bytes: Uint8Array
}

export async function readOverview(base: Frame, update: OverviewUpdate): Promise<Frame | undefined> {
  if (base.token !== update.previous || base.world.historical) return
  const stream = new Response(update.bytes as Uint8Array<ArrayBuffer>).body!.pipeThrough(new DecompressionStream('gzip'))
  const patch = await new Response(stream).json() as Patch
  if (patch.patch !== base.token) return
  const world = mergeView(base.world, patch)
  world.dayProgress = update.progress
  world.achievedSpeed = update.speed
  return { token: update.token, url: base.url, world }
}

function copySpans<T>(old: T[], edits: Rows<T>) {
  const { length, items, spans } = edits
  if (!Number.isSafeInteger(length) || length < 0 || !Array.isArray(spans) || edits.tail !== 0 || edits.fields)
    throw new Error('Invalid marker header')
  const result: T[] = []
  let offset = 0
  for (const span of spans) {
    if (!Array.isArray(span) || span.length !== 3 || !span.every(Number.isSafeInteger)) throw new Error('Invalid marker span')
    const [target, start, count] = span
    if (target < offset || start < 0 || count <= 0 || start + count > old.length || target + count > length)
      throw new Error('Marker span outside view')
    while (offset < target) {
      if (!Object.hasOwn(items, offset)) throw new Error('Missing marker')
      result.push(items[offset++]!)
    }
    for (let i = 0; i < count; i++) result.push(old[start + i]!)
    offset += count
  }
  while (offset < length) {
    if (!Object.hasOwn(items, offset)) throw new Error('Truncated marker list')
    result.push(items[offset++]!)
  }
  if (result.length !== length || Object.keys(items).length + spans.reduce((sum, span) => sum + span[2], 0) !== length)
    throw new Error('Conflicting marker edits')
  return result
}

function updateRows<T>(old: T[], edits?: Rows<T>): T[] {
  if (!edits) return old
  if (edits.spans !== undefined) return copySpans(old, edits)
  if (edits.order) {
    if (edits.order.length !== edits.length || edits.tail !== 0) throw Error('Invalid journey order')
    old = edits.order.map((source, i) => {
      if (source === -1 && Object.hasOwn(edits.items, i)) return edits.items[i]!
      if (!Number.isSafeInteger(source) || source < 0 || source >= old.length) throw Error('Invalid journey reference')
      return old[source]!
    })
  }
  const head = old.slice(0, Math.min(old.length, edits.length) - edits.tail)
  const updated = Object.assign(head, edits.items)
  if (edits.fields) {
    for (const [index, edit] of Object.entries(edits.fields)) {
      if (!old[+index] || +index >= edits.length) throw Error('Missing source row')
      const row = { ...old[+index]!, ...edit.set }
      if (edit.remove) for (const key of edit.remove) delete row[key]
      if (edit.regions || edit.series) {
        const previous = old[+index] as Country
        const country = row as unknown as Country
        if (edit.regions) country.regions = updateRows(previous.regions, edit.regions)
        if (edit.series) {
          const series = previous.economyReport?.links?.series
          const report = country.economyReport
          if (!report?.links || !series || series.length !== edit.series.offset)
            throw Error('Invalid economic history baseline')
          country.economyReport = { ...report, links: { ...report.links, series: series.concat(edit.series.samples) } }
        }
      }
      updated[+index] = row
    }
  }
  if (edits.tail) updated.push(...old.slice(-edits.tail))
  return updated
}

export function mergeView(base: World, patch: Patch): World {
  const world = {
    ...base,
    ...patch.changes,
    journeys: patch.rows.journeys ? updateRows(base.journeys, patch.rows.journeys) : patch.changes?.journeys ?? base.journeys,
    countries: updateRows(base.countries, patch.rows.countries),
    militaryMarkers: updateRows(base.militaryMarkers, patch.rows.militaryMarkers),
  }
  if (world.regionValues == null) delete world.regionValues
  return world
}

export async function readView(url: string, previous: Frame | undefined, signal: AbortSignal): Promise<Frame> {
  const base = previous
  const parameter = base?.url === url ? '&since=' : '&fromView='
  const response = await fetch('/api/v1/worlds' + url + (base?.token ? parameter + base.token : ''), {
    signal, headers: { 'X-Country-Fields': '1', 'X-Marker-Spans': '1', 'X-Journey-Fields': '1', 'X-Nested-Fields': '1' },
  })
  const [progress, speed] = response.headers.get('X-Clock')?.split(',').map(Number) ?? []
  if (response.status === 304 && base) {
    if (base.world.paused || base.world.historical || progress == null || speed == null) return base
    return { ...base, world: { ...base.world, dayProgress: progress, achievedSpeed: speed } }
  }
  if (!response.ok) throw Error('World view HTTP ' + response.status)
  const token = response.headers.get('X-View') ?? ''
  const data = await response.json() as World | Patch
  let world: World
  if ('patch' in data) {
    if (!base) throw new Error('Unexpected patch without a base view')
    if (!base.token || data.patch !== base.token) return readView(url, undefined, signal)
    try { world = mergeView(base.world, data) }
    catch { return readView(url, undefined, signal) }
  } else world = data
  if (progress != null && speed != null) {
    world.dayProgress = progress
    world.achievedSpeed = speed
  }
  return { token, url, world }
}
