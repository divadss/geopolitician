import { mkdirSync, readFileSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'

// A small, independent inset for the region selector. Reading a national
// sheet avoids fetching or reparsing the global polygon layer on selection.
export function regionSheets(regions) {
  const groups = new Map()
  for (const { properties, geometry } of regions.features) {
    const owner = properties.countryId
    if (!/^[\w-]+$/.test(owner)) throw new Error('Invalid map key')
    if (!groups.has(owner)) groups.set(owner, [])
    groups.get(owner).push({ id: properties.id,
      polygons: geometry.type === 'Polygon' ? [geometry.coordinates] : geometry.coordinates })
  }
  const sheets = new Map()
  for (const [owner, items] of groups) {
    const sheet = []
    const points = items.flatMap(item => item.polygons.flat(2))
    const east = points.some(p => p[0] > 170) && points.some(p => p[0] < -170)
    const longitude = lon => east && lon < -90 ? lon + 360 : lon
    const lat = points.reduce((v, p) => v + p[1], 0) / points.length
    const cos = Math.max(.18, Math.cos(lat * Math.PI / 180))
    const west = points.reduce((v, p) => Math.min(v, longitude(p[0])), 540)
    const north = points.reduce((v, p) => Math.max(v, p[1]), -90)
    for (const { id, polygons } of items) {
      let x0 = Infinity, x1 = -Infinity, y0 = Infinity, y1 = -Infinity
      let d = ''
      for (const poly of polygons) {
        for (const ring of poly) {
          let path = '', prior = ''
          for (const [lon, lat] of ring) {
            const x = Math.round((longitude(lon) - west) * cos * 1000)
            const y = Math.round((north - lat) * 1000)
            const point = x + ',' + y
            if (point === prior) continue
            x0 = Math.min(x0, x)
            y0 = Math.min(y0, y)
            x1 = Math.max(x1, x)
            y1 = Math.max(y1, y)
            path += (path ? ' ' : 'M') + point
            prior = point
          }
          if (path) d += path + 'Z'
        }
      }
      if (!d) throw new Error('Missing polygon for ' + id)
      sheet.push({ id, d, x0, y0, x1, y1 })
    }
    // Keep one georeference per file so neighbouring sheets can be placed
    // together without loading the complete world or reprojecting every ring.
    sheet[0].projection = { west, north, cos }
    sheets.set(owner, JSON.stringify(sheet))
  }
  return sheets
}

export function buildInsets(root) {
  mkdirSync(join(root, 'insets'), { recursive: true })
  const regions = JSON.parse(readFileSync(join(root, 'regions.geojson'), 'utf8'))
  for (const [owner, sheet] of regionSheets(regions))
    writeFileSync(join(root, 'insets', owner + '.json'), sheet)
}
