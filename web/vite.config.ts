import { createHash } from 'node:crypto'
import { readFileSync, readdirSync, writeFileSync } from 'node:fs'
import { brotliCompressSync, constants } from 'node:zlib'
import { join, relative } from 'node:path'
import { fileURLToPath } from 'node:url'
import { seatIndex } from './src/capital-places.ts'
import { borderFiles } from './src/state-borders.ts'
import { shapes } from './src/atlas-silhouette.ts'
import type { FeatureCollection, Geometry, MultiPolygon, Polygon } from 'geojson'
import { defineConfig } from 'vite'
import { localize } from './localize.mjs'
import vue from '@vitejs/plugin-vue'
import { buildFlags } from './flags.mjs'
import { buildTiles } from './tiles.mjs'
import { buildInsets, regionSheets } from './region-insets.mjs'
import { regionGeometry } from './region-geometry.mjs'
import { inlandExits, portAnchors } from './port-anchors.mjs'
import { territoryAnchors } from './territory-anchors.mjs'
import { shippingWater } from './freight-water.mjs'

const atlas = createHash('sha256')
for (const directory of ['maps', 'flags']) {
  const root = new URL('./public/' + directory + '/', import.meta.url)
  const files = readdirSync(root, { recursive: true, withFileTypes: true })
    .filter(entry => entry.isFile() && (directory !== 'flags' || entry.name.endsWith('.svg')))
    .map(entry => join(entry.parentPath, entry.name)).sort()
  for (const file of files) atlas.update(relative(fileURLToPath(root), file)).update(readFileSync(file))
}

const countries: FeatureCollection<Geometry, { id: string; color: string }> =
  JSON.parse(readFileSync(new URL('./public/maps/countries.geojson', import.meta.url), 'utf8'))
const colors = Object.fromEntries(countries.features.map(({ properties }) => [properties.id, properties.color]))
const regions = regionGeometry(JSON.parse(readFileSync(new URL('./public/maps/regions.geojson', import.meta.url), 'utf8')))
function links(){
  const pairs=new Set<string>()
  for(const arcs of borderFiles(regions.features).values()){
    for(const [a,b] of arcs)if(b)pairs.add(a<b?a+'/'+b:b+'/'+a)
  }
  return Array.from(pairs).join(' ')
}
const regionData = JSON.stringify(regions)
export default defineConfig(({command})=>({
  build: {
    rolldownOptions: {
      output: {
        codeSplitting: {
          groups: [{ name: 'maplibre', test: /[\\/]node_modules[\\/]maplibre-gl[\\/]/ }],
        },
      },
    },
  },
  plugins: [localize, vue(), { name: 'region-sheets', apply: 'serve', configureServer(server) {
    let sheets: Map<string, string> | undefined
    server.middlewares.use((req, res, next) => {
      if (req.url?.split('?')[0] === '/maps/regions.geojson') {
        res.setHeader('Content-Type', 'application/geo+json')
        res.end(regionData)
        return
      }
      const code = /^\/maps\/insets\/([\w-]+)\.json(?:\?|$)/.exec(req.url ?? '')?.[1]
      if (!code) return next()
      sheets ??= regionSheets(regions)
      const data = sheets.get(code)
      if (!data) return next()
      res.setHeader('Content-Type', 'application/json')
      res.end(data)
    })
  } }, { name: 'precompress-assets', apply: 'build', writeBundle(options, bundle) {
    for (const name of Object.keys(bundle)) {
      if (!/^assets\/.+\.(js|css)$/.test(name)) continue
      const path = join(options.dir!, name)
      const bytes = readFileSync(path)
      if (bytes.length < 4096) continue
      const compressed = brotliCompressSync(bytes, { params: { [constants.BROTLI_PARAM_QUALITY]: 7 } })
      if (compressed.length < bytes.length) writeFileSync(path + '.br', compressed)
    }
  } }, {name:'atlas-vector-tiles', apply:'build', writeBundle(options){
    buildFlags(join(options.dir!, 'flags'))
    writeFileSync(join(options.dir!, 'maps', 'regions.geojson'), regionData)
    buildInsets(join(options.dir!, 'maps'))
    buildTiles(join(options.dir!, 'maps'))
  }}],
  define: {
    __ATLAS_LINKS__: JSON.stringify(links()),
    __ATLAS_SEATS__: JSON.stringify(seatIndex(regions.features)),
    __PORT_ANCHORS__: JSON.stringify(portAnchors()),
    __SHIPPING_WATER__: JSON.stringify(shippingWater([...countries.features,
      ...JSON.parse(readFileSync(new URL('./public/maps/neutral.geojson', import.meta.url), 'utf8')).features])),
    __INLAND_EXITS__: JSON.stringify(inlandExits()),
    __TERRITORY_ANCHORS__: JSON.stringify(territoryAnchors(regions)),
    __ATLAS_REVISION__: JSON.stringify(atlas.update(regionData).update('tiles-v6-insets-v2').digest('hex').slice(0, 16)),
    __LAND_SHAPES__: JSON.stringify(shapes(countries as FeatureCollection<Polygon|MultiPolygon>)),
    __TILED__: command === 'build', __COUNTRY_COLORS__: JSON.stringify(colors),
  },
}))
