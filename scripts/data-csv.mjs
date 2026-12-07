import { readFileSync } from 'node:fs'

export function readCsv(file, delimiter = ',') {
  return parseCsv(readFileSync(file, 'utf8'), file, delimiter)
}

export function parseCsv(contents, source, delimiter = ',') {
  const csv = contents.replace(/^\uFEFF/, '')
  const rows = []
  let row = []
  let value = ''
  let quoted = false
  for (let index = 0; index < csv.length; index++) {
    const character = csv[index]
    if (character === '"') {
      if (quoted && csv[index + 1] === '"') {
        value += '"'
        index++
      } else {
        quoted = !quoted
      }
    } else if (!quoted && (character === delimiter || character === '\n')) {
      row.push(value.replace(/\r$/, ''))
      value = ''
      if (character === '\n') {
        rows.push(row)
        row = []
      }
    } else {
      value += character
    }
  }
  if (value || row.length) rows.push([...row, value.replace(/\r$/, '')])
  const [columns, ...records] = rows.filter(record => record.length > 1 || record[0])
  if (quoted || records.some(record => record.length !== columns.length)) throw new Error('Malformed CSV in ' + source)
  return records.map(record => Object.fromEntries(columns.map((key, index) => {
    const field = record[index]
    return [key, field === 'NA' || field === '' ? null : field]
  })))
}
