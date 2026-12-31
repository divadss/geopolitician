import { territoryTabLabels, type TerritorySection } from './territory-tabs.ts'

export interface AtlasLink {
  world: string
  place: string
  section: TerritorySection
  date: string
}

const prefix = '#atlas?'

// Only a public atlas location belongs in the link. Never copy account queries,
// notification actions, private filters, or the user's previous fragment.
export function atlasAddress(source: URL, {world,place,section,date}: AtlasLink) {
  const url = new URL(source.origin)
  url.pathname = source.pathname
  const params = new URLSearchParams({ world, place, section })
  if (date) params.set('date', date)
  url.hash = prefix + params
  return url.href
}

export function readAtlasLink(hash:string): AtlasLink | undefined {
  if (!hash.startsWith(prefix) || hash.length > 1024) return
  const params = new URLSearchParams(hash.slice(prefix.length))
  const world = params.get('world'), place = params.get('place'), section = params.get('section')
  const date = params.get('date') ?? ''
  if (!world || !place || !section || section === 'battle' || !Object.hasOwn(territoryTabLabels,section)) return
  if (date) {
    if (!/^\d{4}-\d\d-\d\d$/.test(date)) return
    const time = Date.parse(date)
    if (!Number.isFinite(time) || new Date(time).toISOString().slice(0,10) !== date) return
  }
  return { world, place, section:section as TerritorySection, date }
}
