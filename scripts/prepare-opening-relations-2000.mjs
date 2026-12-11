import { readFile, writeFile } from 'node:fs/promises'

const root = new URL('../data/research/inbox/m4-bilateral-relations/', import.meta.url)
const packets = await Promise.all(['cow-land-neighbor-diplomatic-representation-2000',
  'cow-documented-representation-outside-land-pilot-pairs-2000'].map(async batch =>
  JSON.parse(await readFile(new URL(batch + '/packet.json', root), 'utf8'))))
const levels = { 'other-diplomatic-presence': 1, 'chargé-d-affaires-level': 2, 'minister-level': 3, 'ambassador-level': 4 }
const directed = packets.flatMap(packet => packet.records).filter(row => row.metric === 'diplomacy.representation.level')
  .map(row => {
    const match = /-(\d+)-to-(\d+)$/.exec(row.id)
    if (!match) throw new Error('Unrecognized diplomatic exchange record ' + row.id)
    return { from: match[1], to: match[2], iso: row.subject.id, level: levels[row.value] }
  })
const names = new Map()
for (const row of directed) {
  if (names.has(row.from) && names.get(row.from) !== row.iso) throw new Error('Inconsistent country mapping for ' + row.from)
  names.set(row.from, row.iso)
}
const posts = new Map()
for (const row of directed) {
  const to = names.get(row.to)
  if (row.level && row.iso && to && row.iso !== to) posts.set(`${row.iso}/${to}`, { from: row.iso, to, level: row.level })
}

// Qualified game estimates at the opening date. Each row gives both directions.
// The first rows use the bilateral treaty packets. The remaining rows anchor major alignments and rivalries.
const anchors = [
  ['CZE', 'SVK', 74, 77], ['CZE', 'DEU', 65, 60], ['RUS', 'UKR', 27, 21],
  ['JPN', 'KOR', 38, 29], ['JPN', 'CHN', 16, 10], ['JPN', 'RUS', 7, 5],
  ['USA', 'CAN', 76, 80], ['USA', 'MEX', 48, 52], ['USA', 'GBR', 81, 83],
  ['USA', 'JPN', 69, 74], ['USA', 'KOR', 66, 73], ['USA', 'AUS', 72, 81],
  ['USA', 'ISR', 73, 82], ['USA', 'CUB', -58, -67], ['USA', 'IRN', -67, -70],
  ['USA', 'IRQ', -69, -76], ['USA', 'PRK', -66, -75], ['USA', 'CHN', 13, 9], ['USA', 'RUS', 12, 4],
  ['FRA', 'DEU', 79, 81], ['CZE', 'POL', 59, 63], ['POL', 'RUS', -6, -1],
  ['RUS', 'BLR', 68, 77], ['RUS', 'CHN', 35, 38], ['CHN', 'PRK', 41, 54],
  ['CHN', 'TWN', -53, -43], ['KOR', 'PRK', -47, -58], ['JPN', 'PRK', -43, -48],
  ['ISR', 'IRN', -63, -73], ['ISR', 'SYR', -60, -64], ['ISR', 'EGY', 23, 12], ['ISR', 'JOR', 37, 26],
  ['IRN', 'IRQ', -47, -57], ['IRN', 'SAU', -20, -23], ['GRC', 'TUR', -20, -16],
  ['TUR', 'ARM', -42, -50], ['ARM', 'AZE', -60, -66], ['GBR', 'IRL', 49, 45],
  ['AUS', 'NZL', 76, 82], ['BRA', 'ARG', 55, 59], ['ZAF', 'NAM', 41, 52],
].map(([from, to, towardPartner, fromPartner]) => ({ from, to, towardPartner, fromPartner }))

const lines = rows => rows.map(row => '    ' + JSON.stringify(row)).join(',\n')
await writeFile(new URL('../data/catalogs/opening-relations-2000.json', import.meta.url),
  '{\n  "posts": [\n' + lines([...posts.entries()].sort(([a], [b]) => a.localeCompare(b, 'en')).map(([, row]) => row)) +
  '\n  ],\n  "anchors": [\n' + lines(anchors) + '\n  ]\n}\n')
