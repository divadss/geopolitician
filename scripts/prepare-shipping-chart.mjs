// Run from the repository root after changing the atlas coastlines.
import { readFileSync, writeFileSync } from 'node:fs'
import { shippingChart } from '../web/freight-water.mjs'

const coasts = ['countries', 'neutral'].flatMap(name =>
  JSON.parse(readFileSync('web/public/maps/' + name + '.geojson', 'utf8')).features)
writeFileSync('data/catalogs/sea-coasts.txt', shippingChart(coasts))
