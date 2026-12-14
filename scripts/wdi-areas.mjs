// WDI publishes today's statistical areas even for historical observations.
const aliases = { PSE: 'PSX', XKX: 'KOS', SSD: 'SDS' }
export const scenarioId = code => aliases[code] ?? code

// Keep a crisis at the calibration limit instead of treating a published value
// above 100% as missing (which would cause a return to 0% or 2% inflation).
export const inflationInput = rate => Math.max(-.5, Math.min(rate, 1))

// Independent annual series are available for both sides of these later splits.
// Only aggregate demographic flows and rates. A currency area or a price index
// need not have the same coverage as the population.
export function combineDemography(series, population) {
  for (const [government, member] of [['SRB', 'MNE'], ['SDN', 'SDS']]) {
    for (let year = 2000; year <= 2005; year++) {
      const weights = [government, member].map(id => population.get(id + year))
      const [a, b] = [government, member].map(id => series.get(id)?.get(year))
      if (weights.some(n => !Number.isSafeInteger(n) || n <= 0) || !a || !b)
        throw new Error('Incomplete demographic coverage for ' + government + ' ' + year)
      for (const field of ['birthRate', 'deathRate', 'netMigration']) {
        if (![a[field], b[field]].every(Number.isFinite))
          throw new Error('Missing ' + field + ' for ' + government + ' ' + year)
        a[field] = field === 'netMigration' ? a[field] + b[field]
          : Number(((a[field] * weights[0] + b[field] * weights[1]) / (weights[0] + weights[1])).toPrecision(9))
      }
    }
  }
}
