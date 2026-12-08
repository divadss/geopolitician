import { neighborsOf } from './atlas-topology.mjs'
import { aggregateRegion, remapEnergyLinks, sumRegionField } from './region-aggregation.mjs'

const radians = Math.PI / 180

function distance(a, b) {
  const lat = (b.latitude - a.latitude) * radians / 2
  const lon = (b.longitude - a.longitude) * radians / 2
  const chord = Math.sin(lat) ** 2 + Math.cos(a.latitude * radians) * Math.cos(b.latitude * radians) * Math.sin(lon) ** 2
  return Math.asin(Math.sqrt(Math.min(1, chord)))
}

function maxRegions(regions) {
  if (regions.length <= 6) return regions.length
  const area = sumRegionField(regions, 'areaKm2')
  if (area > 70_000 || area / regions.length > 1_250) return regions.length
  if (area <= 200) return 3
  if (area <= 3_000) return 4
  if (area <= 10_000) return 5
  return 6
}

function comparePopulation(a, b) {
  return b.population - a.population || a.id.localeCompare(b.id)
}

function single(region) {
  return { region, members: [region] }
}

function denseGroups(regions, neighbors) {
  const pending = new Map(regions.filter(region => region.areaKm2 <= 750).map(region => [region.id, region]))
  const groups = regions.filter(region => !pending.has(region.id)).map(single)
  for (const [id, first] of pending) {
    pending.delete(id)
    const cluster = [first]
    for (const region of cluster) {
      for (const neighbor of neighbors.get(region.id)) {
        const member = pending.get(neighbor)
        if (!member) continue
        pending.delete(neighbor)
        cluster.push(member)
      }
    }
    if (cluster.length < 4) groups.push(...cluster.map(single))
    else groups.push(...automaticGroups(cluster, neighbors, Math.ceil(sumRegionField(cluster, 'areaKm2') / 3_000)))
  }
  return groups
}

function automaticGroups(regions, neighbors, limit) {
  const targetArea = sumRegionField(regions, 'areaKm2') / limit
  const groups = regions.map(region => ({ regions: [region], anchor: region, area: region.areaKm2 }))
  while (groups.length > limit) {
    groups.sort((a, b) => a.area - b.area || a.anchor.id.localeCompare(b.anchor.id))
    const [smallest, ...others] = groups
    const adjoiningIds = new Set(smallest.regions.flatMap(region => [...neighbors.get(region.id)]))
    const adjacent = others.filter(group => group.regions.some(region => adjoiningIds.has(region.id)))
    const candidates = adjacent.length ? adjacent : others
    const score = group => distance(smallest.anchor, group.anchor) * (1 + group.area / targetArea)
    const target = candidates.reduce((best, group) => score(group) < score(best) ? group : best)
    target.regions.push(...smallest.regions)
    target.area += smallest.area
    if (comparePopulation(smallest.anchor, target.anchor) < 0) target.anchor = smallest.anchor
    groups.shift()
  }

  const names = new Set()
  return groups.sort((a, b) => comparePopulation(a.anchor, b.anchor)).map(group => {
    const members = group.regions.sort(comparePopulation)
    const anchor = members[0]
    const named = members.find(region => !names.has(region.name)) ?? anchor
    names.add(named.name)
    return { region: members.length === 1 ? anchor : aggregateRegion(members, { ...anchor, name: named.name }), members }
  })
}

function plannedGroups(regions, plan, neighbors, countryId) {
  const definitions = Array.isArray(plan) ? plan : plan.groups
  const byId = new Map(regions.map(region => [region.id, region]))
  const used = new Set()
  const groups = definitions.map(({ id, name, members }) => {
    const existing = byId.get(id)
    if (existing?.name === name && members.every(key => key === id || !byId.has(key))) {
      used.add(id)
      return single(existing)
    }
    const areas = members.map(key => {
      const region = byId.get(key)
      if (!region || used.has(key)) throw new Error('Invalid regional assignment for ' + key)
      used.add(key)
      return region
    })
    if (!areas.length) throw new Error('Empty region group ' + id)
    const pending = new Set(members)
    const connected = [members[0]]
    pending.delete(members[0])
    for (const current of connected) {
      for (const neighbor of neighbors.get(current)) {
        if (pending.delete(neighbor)) connected.push(neighbor)
      }
    }
    if (pending.size) throw new Error('Noncontiguous region ' + id + ': ' + [...pending].join(', '))
    const anchor = areas.sort(comparePopulation)[0]
    return { region: aggregateRegion(areas, { ...anchor, id, name }), members: areas }
  })
  const unassigned = regions.filter(region => !used.has(region.id))
  if (unassigned.length && !plan.partial) throw new Error('Missing regional assignments for ' + countryId)
  groups.push(...denseGroups(unassigned, neighbors))
  return groups
}

export function compactRegions(world, features, plans) {
  const neighbors = neighborsOf(features)
  const regionIds = new Map()
  const replacements = new Map()
  const countries = world.countries.map(country => {
    const home = country.regions.filter(region => !region.opening)
    const separatelyCalibrated = country.regions.filter(region => region.opening)
    const limit = maxRegions(home)
    const plan = plans[country.id]
    const groups = plan ? plannedGroups(home, plan, neighbors, country.id) : home.length > limit
      ? automaticGroups(home, neighbors, limit)
      : home.length > 6 ? denseGroups(home, neighbors) : home.map(single)
    let changed = false
    for (const { members, region } of groups) {
      for (const member of members) {
        regionIds.set(member.id, region.id)
        if (member === region) continue
        replacements.set(member.id, { id: region.id, name: region.name })
        changed = true
      }
    }
    for (const region of separatelyCalibrated) regionIds.set(region.id, region.id)
    return !changed ? country :
      { ...country, regions: [...groups.map(group => group.region), ...separatelyCalibrated] }
  })
  return {
    scenario: { ...world, countries, saveGeneration: Math.max(5, world.saveGeneration + 1),
      energyLinks: remapEnergyLinks(world.energyLinks, regionIds) },
    replacements,
  }
}
