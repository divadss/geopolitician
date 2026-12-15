import type { PassengerRoute, RouteEndpoint } from './api'
import { t } from './observer/locale'
import { localPlace } from './observer/place-names'

type Leg = { from: RouteEndpoint; to: RouteEndpoint; mode: PassengerRoute['flow']['mode']; km?: number }
const modes = { road: 'By car', rail: 'By train', sea: 'By ferry', air: 'By plane' }

export function passengerLegs({ from, to, departure, gateway, flow }: PassengerRoute) {
  const legs: Leg[] = []
  if (departure) legs.push({ from, to: departure, mode: flow.access?.mode ?? 'road', km: flow.access?.km })
  legs.push({ from: departure ?? from, to: gateway ?? to, mode: flow.mode })
  if (gateway) legs.push({ from: gateway, to, mode: flow.transfer?.mode ?? 'road', km: flow.transfer?.km })
  return legs
}

export function legLabel(leg: Pick<Leg, 'mode' | 'km'>) {
  return t(modes[leg.mode]) + (leg.km ? ' · ' + leg.km + ' km' : '')
}

export function itinerary(route: PassengerRoute) {
  return [localPlace(route.from.name), ...passengerLegs(route).map(leg => localPlace(leg.to.name))].join(' → ')
}
