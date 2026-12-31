// Maoz & Henderson, World Religion Project 1.1. Only opening rows and prior trends
// are embedded. Later survey waves are optional CLI validation inputs.
import { readFileSync, writeFileSync } from 'node:fs'
import { readCsv } from './data-csv.mjs'
import { religionAliases } from './world-2000-policy.mjs'

const catalog = JSON.parse(readFileSync('data/catalogs/world-2000-profile.json')).religions
const series = new Map()
const ambiguous = { 225: 'CHE', 305: 'AUT', 349: 'SVN', 572: 'SWZ' }
for (const row of readCsv(process.argv[2])) {
  const id = ambiguous[row.state] ?? religionAliases[row.name] ?? row.name
  if (catalog[id] && Number(row.pop) > 0) series.set(id + row.year, row)
}
const groups = {
  Christianity: ['chrstcat', 'chrstprot', 'chrstorth', 'chrstang', 'chrstothr'],
  Islam: ['islmsun', 'islmshi', 'islmibd', 'islmalw', 'islmahm', 'islmnat', 'islmothr'],
  'Traditional and other religions': ['shntgen', 'taogen', 'jaingen', 'bahgen', 'zorogen', 'confgen', 'syncgen', 'anmgen', 'othrgen'],
}
function normal(row) {
  const total = ['chrstgen', 'islmgen', 'hindgen', 'sikhgen', 'budgen', 'judgen', 'nonrelig', ...groups['Traditional and other religions']]
    .reduce((n, k) => n + Math.max(0, +row[k + 'pct'] || 0), 0)
  return Math.max(0, +row.nonreligpct || 0) / Math.max(1, total)
}
const data = {}
const validation = []
for (const [id, { shares }] of Object.entries(catalog)) {
  const row = series.get(id + '2000')
  const before = series.get(id + '1990')
  const prior = row && before ? Math.max(-0.06, Math.min(0.06, normal(row) - normal(before))) : 0
  const mix = []
  for (const [name, columns] of Object.entries(groups)) {
    const values = columns.map(k => Math.max(0, +row?.[k + 'pct'] || 0))
    if (['VAT', 'TLS'].includes(id) && !row && name === 'Christianity') values[0] = 1
    if (row && name !== 'Traditional and other religions') {
      const total = +(name === 'Islam' ? row.islmgenpct : row.chrstgenpct)
      values[values.length - 1] += Math.max(0, total - values.reduce((a,b) => a+b, 0))
    }
    if (!values.some(Boolean)) values[values.length - 1] = 1
    mix.push(...values.map(x => x * (shares[name] || 0) / values.reduce((a,b) => a+b, 0)))
  }
  for (const k of ['Hinduism', 'Buddhism', 'Judaism', 'Sikhism', 'Unaffiliated']) mix.push(shares[k] || 0)
  mix.push(Math.max(0, 1 - mix.reduce((a,b) => a+b, 0)))
  data[id] = { Trend: +prior.toFixed(6), Shares: mix.map(x => +x.toFixed(9)) }
  for (const year of [2005, 2010]) {
    const later = series.get(id + year)
    if (row && later) validation.push([id, year, normal(later)].join(','))
  }
}
writeFileSync('data/catalogs/faith-2000.json', '{\n' + Object.entries(data).map(([id,v]) =>
  '  "' + id + '": ' + JSON.stringify(v)).join(',\n') + '\n}\n')
if (process.argv[3]) writeFileSync(process.argv[3], validation.join('\n'))
