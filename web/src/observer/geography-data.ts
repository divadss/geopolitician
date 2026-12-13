import { request, type HistoricalInfrastructure } from '../api'
import { mapAsset } from '../map-assets'

export type Place = { properties: { name: string; territory: string }; geometry: { coordinates: [number, number] } }
let cities: Promise<Place[]> | undefined
const infrastructure = new Map<string, Promise<HistoricalInfrastructure>>()

// Only the static atlas is shared. Never cache live or historical simulation state here.
export function loadPlaces() {
  return cities ??= fetch(mapAsset('places.geojson')).then(async response => {
    if (!response.ok) throw Error('Atlas HTTP ' + response.status)
    return (await response.json()).features as Place[]
  }).catch(error => { cities = undefined; throw error })
}
export function loadInfrastructure(id: string) {
  let value = infrastructure.get(id)
  if (!value) {
    value = request<HistoricalInfrastructure>('/' + encodeURIComponent(id) + '/infrastructure')
      .catch(error => { infrastructure.delete(id); throw error })
    infrastructure.set(id, value)
  }
  return value
}
