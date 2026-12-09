export const sumRegionField = (regions, key) => regions.reduce((sum, region) => sum + region[key], 0)

export function aggregateRegion(regions, { id, name, longitude, latitude, opening }) {
  const output = sumRegionField(regions, 'monthlyOutputMillions')
  return {
    id, name, population: sumRegionField(regions, 'population'), areaKm2: sumRegionField(regions, 'areaKm2'),
    industrialShare: regions.reduce((sum, region) => sum + region.industrialShare * region.monthlyOutputMillions, 0) / output,
    monthlyOutputMillions: output, energyProduction: sumRegionField(regions, 'energyProduction'),
    essentialEnergy: sumRegionField(regions, 'essentialEnergy'), industrialEnergy: sumRegionField(regions, 'industrialEnergy'),
    openingEnergyStock: sumRegionField(regions, 'openingEnergyStock'), longitude, latitude, opening,
  }
}

export function remapEnergyLinks(energyLinks, regionIds, handleMissing) {
  const links = new Map()
  for (const link of energyLinks) {
    const from = regionIds.get(link.fromRegionId)
    const to = regionIds.get(link.toRegionId)
    if (!from || !to) {
      if (!handleMissing) throw new Error('Unmapped energy shipment from ' + link.fromRegionId + ' to ' + link.toRegionId)
      handleMissing(link, from, to)
    } else if (from !== to) {
      const key = from + '/' + to
      const previous = links.get(key)
      links.set(key, { fromRegionId: from, toRegionId: to, monthlyUnits: (previous?.monthlyUnits ?? 0) + link.monthlyUnits })
    }
  }
  return [...links.values()]
}

export function distributePopulation(population, shares) {
  const exact = shares.map(share => share * (population - shares.length))
  const counts = exact.map(value => Math.floor(value) + 1)
  let remaining = population - counts.reduce((sum, count) => sum + count, 0)
  const order = exact.map((value, index) => ({ index, fraction: value - Math.floor(value) }))
    .sort((a, b) => b.fraction - a.fraction)
  for (const { index } of order) {
    if (remaining-- === 0) break
    counts[index]++
  }
  return counts
}

export function formatScenario({ countries, currencies, energyLinks, shock, ...header }) {
  const start = JSON.stringify(header, null, 2).slice(0, -2)
  const rows = countries.map(country => '    ' + JSON.stringify(country)).join(',\n')
  const finish = JSON.stringify({ currencies, energyLinks, shock }, null, 2).slice(2)
  return start + ',\n  "countries": [\n' + rows + '\n  ],\n' + finish + '\n'
}
