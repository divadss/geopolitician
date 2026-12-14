// All inputs come from packets archived with this scenario. Only the single
// food unit, aggregate flows and regional weights enter the runtime catalog.
export function addRegionalFood(supply, countries, observations, calendar2000, load, kcalPerUnit) {
  const regions = observations('cze-svk-regional-crop-harvests-and-areas-2000-2001')
  const pilot = observations('czsk-one-unit-food-balance-and-prague-market-pilot-2000')
  const national = new Map(countries.map(c => [c.id, c]))
  const positive = n => Number.isFinite(n) && n > 0
  const byId = (rows, id) => {
    const matches = rows.filter(r => r.id === id)
    if (matches.length !== 1 || !positive(matches[0].value)) throw new Error('Invalid food observation ' + id)
    return matches[0]
  }
  // Eurostat NUTS 2 in source order. Retain all constituent regions even
  // where the packet could only identify their umbrella government.
  const groups = {
    CZE: [['CZ-10'], ['CZ-20'], ['CZ-31', 'CZ-32'], ['CZ-41', 'CZ-42'],
      ['CZ-51', 'CZ-52', 'CZ-53'], ['CZ-63', 'CZ-64'], ['CZ-71', 'CZ-72'], ['CZ-80']],
    SVK: [['SK-BL'], ['SK-NI', 'SK-TA', 'SK-TC'], ['SK-BC', 'SK-ZI'], ['SK-KI', 'SK-PV']]
  }
  for (const [id, blocks] of Object.entries(groups)) {
    const names = new Set(blocks.flat())
    const local = national.get(id).regions
    if (names.size !== local.length || local.some(r => !names.has(r.id))) throw new Error('Incomplete region map ' + id)
    const annualDemand = byId(pilot, 'food-unit-' + id.toLowerCase() + '-human-consumption-2000').value
    const regionalHarvest = blocks.map((ids, i) => {
      const area = ids[0].slice(0, 2).toLowerCase() + '0' + (i + 1)
      const row = byId(regions, 'crop-nuts2-' + area + '-cereals-for-grain-2000-harvest-standard-moisture')
      if (!calendar2000(row.period) || row.unit !== '1000_tonnes' || ![id, ...ids].includes(row.subject.id))
        throw new Error('Invalid regional harvest ' + area)
      return { regions: ids, weight: row.value }
    })
    supply[id] = { ...supply[id], annualDemand, regionalHarvest }
  }

  // Reproduce the CZ/SK aggregate proxy for all 20 directions. Opening-input
  // already resolves the exporter/importer mirrors and missing observations.
  const factor = byId(pilot, 'food-unit-cze-conversion-cereals-domestic-supply-2000').value
  const corridors = observations('central-europe-food-goods-corridors-and-trade-gaps-1999-2001')
  const area = ['CZE', 'SVK', 'AUT', 'DEU', 'POL']
  for (const from of area) for (const to of area) {
    if (from === to) continue
    const key = from + '-' + to + '-goods'
    const rows = corridors.filter(r => r.subject.id === key && calendar2000(r.period) &&
      /^food\.trade\.(wheat|rye|barley|oats|maize|rice)\.net-mass\.opening-input$/.test(r.metric))
    if (rows.length !== 6 || new Set(rows.map(r => r.metric)).size !== 6 ||
        rows.some(r => r.unit !== 'tonne' || !Number.isFinite(r.value) || r.value < 0))
      throw new Error('Incomplete corridor ' + key)
    const annual = Number((rows.reduce((s, r) => s + r.value, 0) * factor / 1000).toFixed(3))
    const reported = pilot.find(r => r.subject.id === key && r.unit === 'food_unit_per_year')
    if (!positive(annual) || reported && reported.value !== annual) throw new Error('Invalid corridor ' + key)
    const shipments = supply[from].annualShipments ??= {}
    shipments[to] = annual
  }

  // For the four remaining MAFF deficit countries there is no partner
  // breakdown. Use the same sample's surplus countries as potential suppliers.
  const suppliers = Object.keys(supply).filter(id => supply[id].selfSufficiency > 1).sort()
  for (const id of ['CHE', 'GBR', 'ITA', 'SWE']) {
    const share = Number((1 - supply[id].selfSufficiency).toFixed(4))
    if (!(share > 0 && share < 1) || !suppliers.length || supply[id].imports) throw new Error('Invalid import proxy ' + id)
    supply[id].imports = { share, suppliers, estimatedSuppliers: true }
  }

  const relief = (task, batch) => load('data/research/inbox/' + task + '/' + batch + '/packet.json').records
  const aid = batch => relief('m4-sanctions-aid', batch)
  const receipts = aid('eth-eri-sle-food-aid-receipts-1999-2003').filter(r => calendar2000(r.period))
  const operations = aid('eth-eri-sle-wfp-annual-operations-1999-2003')
  const needs = relief('m4-humanitarian', 'eth-eri-civilian-displacement-and-recovery-2000-2003')
  const reach = {
    ETH: byId(needs, 'eth-emergency-food-2000-needs-lower-bound'),
    ERI: byId(operations, 'wfp-eri-2000-idps-identified'),
    SLE: byId(operations, 'wfp-sle-2000-caseload'),
    COD: byId(operations, 'wfp-cod-2000-emergency-ration-recipients-lower-bound'),
    GIN: byId(operations, 'wfp-gin-2000-sierra-liberia-and-idps')
  }

  // Approximate kcal/kg from matched annual food-use mass and daily energy
  // in the five archived FAO pilot countries. No prices or funding records.
  const balances = [
    ...observations('pilot-cereals-fao-calendar-balances-1999-2001'),
    ...observations('pilot-fao-secondary-commodities-calendar-balances-1999-2001')
  ].filter(r => calendar2000(r.period) && positive(r.value))
  const density = items => {
    let mass = 0, energy = 0
    for (const item of items) {
      const base = 'food.' + item + '.food-supply.'
      for (const row of balances.filter(r => r.metric === base + 'per-capita' && r.unit === 'kg_per_inhabitant_per_year')) {
        const match = balances.find(r => r.subject.id === row.subject.id &&
          r.metric === base + 'energy' && r.unit === 'kcal_per_inhabitant_per_day')
        if (!match) continue
        mass += row.value
        energy += match.value * 366
      }
    }
    const result = energy / mass
    if (!positive(result) || result > 10000) throw new Error('Invalid kcal/kg for ' + items)
    return result
  }
  const wheat = density(['wheat'])
  const energyByItem = {
    'wheat-wheat-flour': wheat,
    'bulgur-wheat-total': wheat,
    'rice-total': byId(observations('japan-wfp-north-korea-emergency-food-2000'), 'jpn-prk-grant-energy-2000').value * 10,
    'coarse-grains': density(['maize', 'barley', 'sorghum', 'millet']),
    'pulses-total': density(['dry-peas', 'dry-beans', 'other-pulses']),
    'sugar-total': density(['raw-sugar-equivalent']),
    'vegetable-oils': density(['soybean-oil', 'groundnut-oil', 'sunflower-oil', 'rape-and-mustard-oil'])
  }
  for (const [id, row] of Object.entries(reach)) {
    if (row.subject.id !== id || row.unit !== 'people' || row.period.start.slice(0, 4) !== '2000' ||
        row.value > national.get(id).population) throw new Error('Invalid relief reach ' + id)
    const rows = receipts.filter(r => r.subject.id === id)
    const totals = rows.filter(r => /\.(cereals|non-cereals)$/.test(r.metric))
    const items = rows.filter(r => !totals.includes(r))
    const sum = list => list.reduce((s, r) => s + r.value, 0)
    if (rows.length && (totals.length !== 2 || sum(totals) !== sum(items) ||
        rows.some(r => r.unit !== 'tonnes' || !positive(r.value)))) throw new Error('Receipt totals disagree for ' + id)
    // Skip unspecified blends, dried fruit and dairy forms. The remaining
    // energy is a partial benchmark for distribution, never a new stock.
    const kcal = items.reduce((s, r) => s + r.value * 1000 * (energyByItem[r.metric.split('.').at(-1)] ?? 0), 0)
    const monthlyUnits = kcal ? Number((kcal / kcalPerUnit / 12).toFixed(6)) : undefined
    if (['ETH', 'ERI', 'SLE'].includes(id) && !positive(monthlyUnits)) throw new Error('Missing aid for ' + id)
    supply[id].relief = { people: row.value, monthlyUnits }
  }
}
