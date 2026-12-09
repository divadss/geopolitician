import { createHash } from 'node:crypto'
import { readFileSync, writeFileSync } from 'node:fs'
import { join, resolve } from 'node:path'
import { pathToFileURL } from 'node:url'
import { gunzipSync } from 'node:zlib'

const [input, output = 'data/inputs/czech-cadastres-2015.geojson'] = process.argv.slice(2)
if (!input) throw new Error('Provide the directory with the four archived VFR files and the import dependencies.')
const dependencies = join(resolve(input), 'node_modules')
const { DOMParser } = await import(pathToFileURL(join(dependencies, '@xmldom/xmldom/lib/index.js')))
const { default: proj4 } = await import(pathToFileURL(join(dependencies, 'proj4/dist/proj4-src.js')))
const catalog = JSON.parse(readFileSync('data/catalogs/czech-cadastral-transfers.json', 'utf8'))
const prefix = 'urn:cz:isvs:ruian:schemas:'
const vfr = prefix + 'VymennyFormatTypy:v1'
const cadastre = prefix + 'KatUzIntTypy:v1'
const municipality = prefix + 'ObecIntTypy:v1'
const gml = 'http://www.opengis.net/gml/3.2'
const sourceCrs = '+proj=krovak +lat_0=49.5 +lon_0=24.8333333333333 +alpha=30.2881397527778 ' +
  '+k=0.9999 +x_0=0 +y_0=0 +ellps=bessel +towgs84=570.8,85.7,462.8,4.998,1.587,5.261,3.56 +units=m +no_defs'
const projection = proj4(sourceCrs, 'WGS84')

function expectOne(parent, namespace, name) {
  const found = parent.getElementsByTagNameNS(namespace, name)
  if (found.length !== 1) throw new Error('Expected one ' + name)
  return found.item(0)
}

function coordinates(node, minimumPairs) {
  const values = node.textContent.trim().split(/\s+/).map(Number)
  if (values.length < 2 * minimumPairs || values.length % 2 !== 0 || !values.every(Number.isFinite))
    throw new Error('Invalid S-JTSK coordinate list')
  const points = []
  for (let index = 0; index < values.length; index += 2) {
    const point = projection.forward([values[index], values[index + 1]])
    if (point[0] < 12 || point[0] > 19 || point[1] < 48 || point[1] > 52)
      throw new Error('Projected coordinate is outside Czechia')
    points.push(point.map(value => Number(value.toFixed(7))))
  }
  return points
}

const features = []
for (const group of catalog.groups) {
  const date = catalog.snapshot.replaceAll('-', '')
  const file = date + '_OB_' + group.archiveMunicipality + '_UKSH.xml.gz'
  const archive = readFileSync(join(input, file))
  if (createHash('sha256').update(archive).digest('hex') !== catalog.archiveSha256[file])
    throw new Error('Archived VFR checksum mismatch for ' + file)
  const xml = gunzipSync(archive).toString('utf8')
  if (/<!DOCTYPE/i.test(xml)) throw new Error('Unexpected XML document type in ' + file)
  const document = new DOMParser({ onError(level, message) { throw new Error(level + ': ' + message) } })
    .parseFromString(xml, 'application/xml')
  const expected = new Map(Object.entries(group.cadastres))
  const records = Array.from(document.getElementsByTagNameNS(vfr, 'KatastralniUzemi'))
    .filter(node => node.hasAttributeNS(gml, 'id'))
  for (const record of records) {
    const kod = expectOne(record, cadastre, 'Kod').textContent
    if (!expected.has(kod)) continue
    const nazev = expectOne(record, cadastre, 'Nazev').textContent
    const parent = Number(expectOne(expectOne(record, cadastre, 'Obec'), municipality, 'Kod').textContent)
    if (expected.get(kod) !== nazev || parent !== group.archiveMunicipality)
      throw new Error('Archived record does not match the statutory transfer for ' + kod)
    expected.delete(kod)

    const surface = expectOne(expectOne(record, cadastre, 'OriginalniHranice'), gml, 'MultiSurface')
    const point = expectOne(expectOne(record, cadastre, 'DefinicniBod'), gml, 'MultiPoint')
    for (const item of [surface, point]) {
      if (item.getAttribute('srsName') !== 'urn:ogc:def:crs:EPSG::5514' || item.getAttribute('srsDimension') !== '2')
        throw new Error('Unexpected GML projection for ' + kod)
    }
    const polygons = Array.from(surface.getElementsByTagNameNS(gml, 'Polygon')).map(polygon => {
      const shell = expectOne(polygon, gml, 'exterior')
      return [shell, ...Array.from(polygon.getElementsByTagNameNS(gml, 'interior'))].map(ring => {
        const points = coordinates(expectOne(ring, gml, 'posList'), 4)
        if (points[0].join() !== points.at(-1).join()) throw new Error('Open polygon ring for ' + kod)
        return points
      })
    })
    if (!polygons.length) throw new Error('Missing archived polygon for ' + kod)
    const referencePoint = coordinates(expectOne(point, gml, 'pos'), 1)[0]
    features.push({
      type: 'Feature',
      properties: { kod: Number(kod), nazev, archiveMunicipality: parent, referencePoint },
      geometry: polygons.length === 1 ? { type: 'Polygon', coordinates: polygons[0] } : { type: 'MultiPolygon', coordinates: polygons },
    })
  }
  if (expected.size) throw new Error('Missing archived cadastral codes in ' + file + ': ' + [...expected.keys()].join(', '))
}
features.sort((a, b) => a.properties.kod - b.properties.kod)
writeFileSync(output, JSON.stringify({ type: 'FeatureCollection', features }) + '\n')
console.log('Extracted ' + features.length + ' archived cadastral polygons.')
