export function openingRegionalTotals(world, history) {
  const rates = new Map(world.currencies.map(currency => [currency.id, currency.unitsPerDollar]))
  const countryById = new Map(world.countries.map(country => [country.id, country]))
  const membersByGovernment = Map.groupBy(world.countries, country => {
    const identity = history.territories[country.id]
    return identity?.status === 'Constituent territory' ? identity.sovereign : country.id
  })

  return new Map([...membersByGovernment].map(([id, members]) => {
    const government = countryById.get(id)
    if (!government) throw new Error('Missing government for ' + id)
    const totals = { population: 0, areaKm2: 0, annualOutputUsd: 0, debtUsd: 0, industrialPopulation: 0 }
    let workers = 0, employed = 0, purchasingPower = 0, satisfaction = 0, education = 0, health = 0
    for (const member of members) {
      const rate = rates.get(member.currencyId)
      if (!(rate > 0)) throw new Error('Missing opening exchange rate for ' + member.id)
      totals.debtUsd += member.openingDebtMillions * 1_000_000 / rate
      for (const region of member.regions) {
        const opening = region.opening ?? member.opening ?? government.opening
        if (!opening) throw new Error('Missing opening statistics for ' + region.id)
        const population = region.population
        const laborForce = opening.laborForceShare * population
        totals.population += population
        totals.areaKm2 += region.areaKm2
        totals.annualOutputUsd += region.monthlyOutputMillions * 12_000_000 / rate
        totals.industrialPopulation += region.industrialShare * population
        workers += laborForce
        employed += laborForce * opening.employment
        purchasingPower += opening.purchasingPower * population
        satisfaction += opening.satisfaction * population
        education += opening.educationCoverage * population
        health += opening.healthCoverage * population
      }
    }

    const population = totals.population
    return [id, {
      ...totals, memberIds: members.map(member => member.id), employment: employed / workers,
      laborForceShare: workers / population, purchasingPower: purchasingPower / population,
      satisfaction: satisfaction / population, educationCoverage: education / population,
      healthCoverage: health / population, industrialShare: totals.industrialPopulation / population,
    }]
  }))
}

export function applyOpeningRegionalTotals(atlas, totals) {
  for (const country of atlas.countries) {
    const opening = totals.get(country.id)
    if (!opening) throw new Error('Missing opening regions for ' + country.id)
    country.population = opening.population
    country.areaKm2 = opening.areaKm2
    country.gdpPerCapita = opening.annualOutputUsd / opening.population
  }
}
