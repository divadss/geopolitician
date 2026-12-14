import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'

const batch = 'small-island-climate-and-land-cover-1999-2000'
const file = new URL(`../data/research/inbox/m3-physical/${batch}/packet.json`, import.meta.url)

// A single reanalysis point supplies a climate class where neither the coarse
// nor fine land grid resolved a cell. It provides no terrestrial cover fractions.
export function applyIslandClimate(regions) {
  const data = JSON.parse(readFileSync(file, 'utf8').replace(/^\uFEFF/, ''))
  assert.ok(data.state === 'ready' && data.batch_id === batch)
  const estimates = data.records.filter(row => row.metric === 'climate.koppen-regional-estimate')
  const ids = new Set()
  for (const row of estimates) {
    const id = row.subject.id
    assert.ok(!ids.has(id) && row.subject.kind === 'region' && regions[id], id)
    ids.add(id)
    assert.ok(row.status === 'qualified-estimate' && row.period.start === '1981-01-01' && row.period.end === '2000-12-31')
    assert.ok(row.citations.some(c => c.source_id === 'kg-method'))
    assert.ok(row.citations.some(c => c.source_id.startsWith('power-') && data.sources.some(s => s.id === c.source_id)))
    const climate = { Aw: 'Tropical', Am: 'Tropical', BSh: 'Arid' }[row.value]
    assert.ok(climate && ['low', 'medium'].includes(row.estimation.confidence))
    const quality = `NASA POWER 1981–2000 · regional estimate ${row.value} · ${row.estimation.confidence} confidence`
    if (regions[id].climate == null || regions[id].climate.quality.startsWith('NASA POWER '))
      regions[id].climate = { shares: { [climate]: 1 }, quality, samples: 1 }
  }
  assert.equal(ids.size, 4)
}
