import { createHash } from 'node:crypto'
import { existsSync, readFileSync, readdirSync, writeFileSync } from 'node:fs'
import { createRequire } from 'node:module'
import { resolve } from 'node:path'
import { readFlagSymbols } from './opening-flag-assets.mjs'

const [input, archive, sheet = '.local/m3-flag-comparison.html', output = 'data/catalogs/flag-artwork-audit-2000.json'] = process.argv.slice(2)
if (!input || !archive) throw new Error('Provide the extracted Factbook flag inputs and the original ZIP.')
const dependencies = createRequire(resolve(input, 'package.json'))
const { Resvg } = dependencies('@resvg/resvg-js')
const jpeg = dependencies('jpeg-js')
const read = file => JSON.parse(readFileSync(file, 'utf8'))
const symbols = readFlagSymbols(readFileSync('web/public/flags/catalog.svg', 'utf8'))
const world = read('data/scenarios/00-world.json')
const history = read('data/catalogs/world-2000-profile.json')
const reference = read('data/catalogs/flag-reference-1999.json')
const normalize = title => title.normalize('NFKD').toLowerCase().replace(/[^a-z]/g, '')
const images = new Map()
for (const filename of readdirSync(input).filter(name => /^[a-z]{2}\.html$/.test(name))) {
  const contents = readFileSync(resolve(input, filename), 'latin1')
  const title = /CIA -- The World Factbook 2000 -- ([^\r\n<]+)/i.exec(contents)?.[1]?.trim()
  const image = /src=["']\.\.\/flags\/([a-z]{2}-flag\d*)\.(?:jpg|gif)["']/i.exec(contents)?.[1]
  if (title && image && existsSync(resolve(input, image + '.jpg')))
    images.set(normalize(title), { title, image: image + '.jpg' })
}
const exceptions = { SRB: 'Serbia and Montenegro', USA: 'United States', STP: 'Sao Tome and Principe' }
const sha256 = value => createHash('sha256').update(value).digest('hex')
const counts = { columns: 36, rows: 26 }
const rows = []
const escape = text => text.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;')

function artworkDistance(current, original) {
  const a = current.pixels
  const b = original.data
  let total = 0
  for (let y = 0; y < counts.rows; y++) {
    for (let x = 0; x < counts.columns; x++) {
      // Sample cell interiors and avoid the one-pixel frame in the printed reference art.
      const u = 0.025 + 0.95 * (x + 0.5) / counts.columns
      const v = 0.025 + 0.95 * (y + 0.5) / counts.rows
      const at = 4 * (Math.floor(v * current.height) * current.width + Math.floor(u * current.width))
      const bt = 4 * (Math.floor(v * original.height) * original.width + Math.floor(u * original.width))
      for (let channel = 0; channel < 3; channel++) {
        const opacity = a[at + 3] / 255
        const currentChannel = a[at + channel] * opacity + 255 * (1 - opacity)
        total += Math.abs(currentChannel - b[bt + channel])
      }
    }
  }
  return Math.round(total / (3 * counts.columns * counts.rows) * 100) / 100
}

for (const country of world.countries.filter(country => history.nuclearPolicies[country.id])) {
  const identity = history.territories[country.id]
  const id = identity.flag
  const title = reference.territories[country.id]?.title ?? exceptions[country.id] ?? country.name
  const archived = images.get(normalize(title))
  const symbol = symbols.get(id)
  if (!archived || !symbol) continue
  const archivedJpeg = readFileSync(resolve(input, archived.image))
  const original = jpeg.decode(archivedJpeg)
  const [, , width, height] = symbol.match(/viewBox="([^"]+)"/)[1].split(/\s+/).map(Number)
  const current = new Resvg(`<svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink"
    xmlns:vectornator="http://vectornator.io" xmlns:inkscape="http://www.inkscape.org/namespaces/inkscape"
    xmlns:sodipodi="http://sodipodi.sourceforge.net/DTD/sodipodi-0.dtd"
    width="104" height="78" viewBox="0 0 ${width} ${height}" preserveAspectRatio="none">${symbol}
    <use xlink:href="#flag-${id}" width="${width}" height="${height}"/></svg>`,
    { font: { loadSystemFonts: false } }).render()
  const difference = artworkDistance(current, original)
  rows.push({
    identity: country.id,
    title: archived.title,
    historicalImage: archived.image,
    imageSha256: sha256(archivedJpeg),
    catalogFlag: id,
    catalogFlagSha256: identity.flagHash,
    meanRgbDistance: difference,
    embedded: { current: current.asPng().toString('base64'), archived: archivedJpeg.toString('base64') },
  })
}
rows.sort((a, b) => b.meanRgbDistance - a.meanRgbDistance || a.title.localeCompare(b.title))
if (rows.length < 190) throw new Error('Too few government flags matched the archival register.')
const archiveHash = sha256(readFileSync(archive))
const methodology = 'Country flag artwork compared at equivalent normalized positions against the 2000 CIA Factbook. Composition, color and printing differences contribute to the score. Individual legal dates and variants require separate evidence.'
writeFileSync(output, JSON.stringify({
  opening: world.start,
  source: {
    name: 'Central Intelligence Agency · The World Factbook 2000',
    url: 'https://github.com/MilkMp/CIA-World-Factbooks-Archive-1990-2025/releases/tag/raw-sources-v1',
    version: '2000 edition, archived original HTML and JPEG files',
    license: 'US public domain',
    sha256: archiveHash,
  },
  methodology,
  compared: Object.fromEntries(rows.map(({ identity, embedded: _embedded, ...row }) => [identity, row])),
}, null, 2) + '\n')
writeFileSync(sheet, `<!doctype html><html lang="en"><meta charset="utf-8"><title>Opening flag comparison</title>
<style>body{font:16px system-ui;margin:2rem;color:#242c33}main{display:grid;grid-template-columns:repeat(auto-fill,minmax(210px,1fr));gap:1rem}
article{border:1px solid #87979f;padding:1rem}h2{font-size:1rem}figure{display:inline-block;margin:.3rem}
img{display:block;width:82px;height:60px;object-fit:contain;background:#eef0f2}figcaption,small{font-size:.8rem}</style>
<h1>Opening flag comparison</h1><p>${methodology}</p><main>
${rows.map(row => `<article><h2>${escape(row.title)}</h2><figure><img alt="" src="data:image/png;base64,${row.embedded.current}">
<figcaption>Game</figcaption></figure><figure><img alt="" src="data:image/jpeg;base64,${row.embedded.archived}">
<figcaption>Factbook</figcaption></figure><p><small>Mean RGB distance ${row.meanRgbDistance}</small></p></article>`).join('\n')}
</main></html>\n`)
console.log('Compared ' + rows.length + ' archived flags.')
