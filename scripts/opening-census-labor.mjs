import { readFileSync } from 'node:fs'

// Each census has its own age range. The scenario divides the labor force
// by the entire population, including those outside the age range.
export function readCensusLabor(id, reference) {
  const batch = reference?.laborBatch
  if (!batch) return
  if (!/^[a-z0-9-]+$/.test(batch) || reference.kind !== 'census') throw new Error('Invalid labor census for ' + id)
  const path = 'data/research/inbox/m3-opening-statistics/' + batch + '/packet.json'
  const packet = JSON.parse(readFileSync(path, 'utf8'))
  if (packet.task_id !== 'm3-opening-statistics' || packet.batch_id !== batch || packet.state !== 'ready')
    throw new Error('Invalid labor census packet ' + batch)
  const sources = new Map(packet.sources.map(row => [row.id, row]))
  const rows = Map.groupBy(packet.records, row => row.subject.id)
  function counts(area, population) {
    function count(metric) {
      const matches = rows.get(area)?.filter(row => row.metric === metric)
      const row = matches?.[0]
      if (matches?.length !== 1 || row.subject.kind !== (area === id ? 'government' : 'region') ||
          row.subject.mapping !== 'exact' || row.status !== 'documented' || row.unit !== 'people' ||
          row.period.kind !== 'as-of' || row.period.start !== reference.date || row.period.end !== reference.date ||
          !Number.isSafeInteger(row.value) || row.value < 0 ||
          !row.citations.length || !row.citations.every(citation => sources.has(citation.source_id)))
        throw new Error('Invalid census count ' + area + '/' + metric)
      return row.value
    }
    const workforce = count('labor.force.resident')
    const employed = count('labor.employed.resident')
    const workingAge = count('demography.population.resident.age-' + (reference.ages ?? '15-plus'))
    if (count('demography.population.resident') !== population || workingAge > population ||
        workforce > workingAge || !workforce || employed + count('labor.unemployed.resident') !== workforce)
      throw new Error('Census counts do not reconcile for ' + area)
    return { workforce, employed, workingAge }
  }
  const national = counts(id, reference.total)
  const regions = new Map(Object.entries(reference.regions ?? {}).map(([area, population]) => [area, counts(area, population)]))
  for (const [field, total] of Object.entries(national)) {
    if (regions.size && [...regions.values()].reduce((sum, region) => sum + region[field], 0) !== total)
      throw new Error('Regional labor census totals do not reconcile for ' + id + '/' + field)
  }
  const citation = rows.get(id).find(row => row.metric === 'labor.force.resident').citations[0]
  const source = sources.get(citation.source_id)
  return {
    sourceId: reference.regions ? batch : source.id,
    source: { name: source.publisher + ' · ' + source.title, url: source.url, year: Number(reference.date.slice(0, 4)) },
    employment: reference.keepEmployment ? undefined : national.employed / national.workforce,
    laborForceShare: national.workforce / reference.total,
    regions,
  }
}

export function applyCensusLabor(country, reference) {
  const labor = readCensusLabor(country.id, reference)
  if (!labor) return false
  const areas = country.regions.filter(region => labor.regions.has(region.id))
  const scale = areas.reduce((total, region) => total + region.population, 0) / reference.total
  let changed = false
  function assign(target, employment, laborForceShare) {
    if (target.opening?.employment === employment && target.opening.laborForceShare === laborForceShare) return
    target.opening = { ...(target.opening ?? country.opening), employment, laborForceShare }
    changed = true
  }
  assign(country, labor.employment ?? country.opening.employment, labor.laborForceShare)
  for (const region of areas) {
    const { workforce, employed } = labor.regions.get(region.id)
    // Apply the same scaling to every state's workers, even when residents round to whole people.
    assign(region, employed / workforce, scale * workforce / region.population)
  }
  return changed
}
