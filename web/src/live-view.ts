import type { World } from './api'

type Rows<T> = {
  length: number; tail: number; items: Record<number, T>
  fields?: Record<number, { set: Partial<T>; remove?: (keyof T)[] }>
}
type Patch = {
  patch: string
  changes: Partial<World>
  rows: { [K in 'countries' | 'militaryMarkers']?: Rows<World[K][number]> }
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

function updateRows<T>(old: T[], edits?: Rows<T>) {
  if (!edits) return old
  const head = old.slice(0, Math.min(old.length, edits.length) - edits.tail)
  const updated = Object.assign(head, edits.items)
  if (edits.fields) {
    for (const [index, edit] of Object.entries(edits.fields)) {
      const row = { ...old[+index]!, ...edit.set }
      if (edit.remove) for (const key of edit.remove) delete row[key]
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
    signal, headers: { 'X-Country-Fields': '1' },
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
    if (!base || data.patch !== base.token) return readView(url, undefined, signal)
    world = mergeView(base.world, data)
  } else world = data
  if (progress != null && speed != null) {
    world.dayProgress = progress
    world.achievedSpeed = speed
  }
  return { token, url, world }
}
