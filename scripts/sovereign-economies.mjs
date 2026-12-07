import { aggregateRegion, remapEnergyLinks } from './region-aggregation.mjs'

export function mergeTerritoryEconomies(world, sovereigns, owners, regionsById, territories) {
  const countries = world.countries.filter(country => sovereigns.has(country.id))
    .map(country => ({ ...country, regions: country.regions.map(region => ({ ...region })) }))
  const countryById = new Map(countries.map(country => [country.id, country]))
  const regionById = new Map(countries.flatMap(country => country.regions.map(region => [region.id, region])))
  const remapped = new Map([...regionById.keys()].map(id => [id, id]))
  const exchangeRates = new Map(world.currencies.map(currency => [currency.id, currency.unitsPerDollar]))
  for (const source of world.countries) {
    const owner = countryById.get(owners.get(source.id))
    if (!owner || owner.id === source.id) continue
    const feature = regionsById.get(source.id)
    const exchange = exchangeRates.get(owner.currencyId) / exchangeRates.get(source.currencyId)
    const region = aggregateRegion(source.regions, {
      ...territories.get(source.id), name: feature.properties.name, opening: source.opening,
    })
    region.monthlyOutputMillions *= exchange
    owner.regions.push(region)
    owner.openingDebtMillions += source.openingDebtMillions * exchange
    regionById.set(region.id, region)
    for (const part of source.regions) remapped.set(part.id, region.id)
  }

  const energyLinks = remapEnergyLinks(world.energyLinks, remapped, (link, from, to) => {
    // The base trade calibration set matching domestic supply aside for net imports and exports.
    if (from) regionById.get(from).energyProduction -= link.monthlyUnits
    if (to) regionById.get(to).energyProduction += link.monthlyUnits
  })

  const usedCurrencies = new Set(countries.map(country => country.currencyId))
  return {
    ...world, saveGeneration: world.saveGeneration + 1, countries,
    currencies: world.currencies.filter(currency => usedCurrencies.has(currency.id)), energyLinks,
  }
}
