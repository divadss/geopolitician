// Browser-only experiment served by bench-workers.mjs in an isolated Playwright context.
import { armyBadges } from './map-scale.js'
import { mergeView } from './live-view.js'
import { czechPlaces } from './place-labels.js'

const now = () => performance.now()
const fold = s => s.normalize('NFD').replace(/\p{M}/gu, '').toLowerCase().trim()
let entries

// Only static search keys. Vue actions, translations of hints, news and parties stay out of this workload.
function index({ countries, places, sites }) {
  entries = []
  function add(name, aliases) {
    const key = fold(name)
    entries.push({ key, text: key + ' ' + fold([name, czechPlaces[name], ...aliases].join(' ')) })
  }
  for (const c of countries) for (const r of c.regions) add(r.name, [r.id, ...r.aliases ?? []])
  for (const { properties: p } of places) add(p.name, [p.territory])
  for (const s of sites) add(s.name, [s.location])
  return entries.length
}

function search(input) {
  const q = fold(input)
  const exact = [], prefixes = [], matches = []
  for (let i = 0; i < entries.length; i++) {
    const { key, text } = entries[i]
    if (key === q) {
      exact.push(i)
      if (exact.length === 40) break
    } else if (prefixes.length < 40 && key.startsWith(q)) prefixes.push(i)
    else if (matches.length < 40 && text.includes(q)) matches.push(i)
  }
  return exact.concat(prefixes, matches).slice(0, 40)
}

const tasks = {
  ping: () => true,
  keys: () => entries,
  rawIndex: buffers => index(decodeGeo(buffers)),
  index, search,
  badges: rows => armyBadges(rows, 'region'),
  json: buffer => new Response(buffer).json(),
  colors: values => Uint8Array.from(values, bin),
}

function bin(value) {
  if (!Number.isFinite(value)) return 255
  let i = 0
  for (const bound of [5000, 10000, 20000, 40000]) if (value >= bound - 1e-10) i++
  return i
}

if (typeof window === 'undefined') {
  self.onmessage = async ({ data: { name, input } }) => {
    const start = now()
    const result = await tasks[name](input)
    self.postMessage({ result, work: now() - start }, result instanceof Uint8Array ? [result.buffer] : [])
  }
}

function decodeGeo(buffers) {
  const decoder = new TextDecoder()
  const [atlas, cities, infrastructure] = buffers.map(buf => JSON.parse(decoder.decode(buf)))
  return { countries: atlas.countries, places: cities.features, sites: infrastructure.sites }
}

async function get(path, headers) {
  const response = await fetch(path, { headers })
  if (!response.ok) throw Error(path + ' HTTP ' + response.status)
  return response
}

export async function run() {
  const path = '/api/v1/worlds/world-2000'
  const overview = path + '?layers=16&overview=true'
  const base = await get(overview)
  const token = base.headers.get('x-view')
  const world = await base.json()
  const patch = await (await get(overview + '&territory=CZE&fromView=' + token, { 'X-Country-Fields': '1' })).arrayBuffer()
  if ((await tasks.json(patch)).patch !== token) throw Error('Expected a real field patch')
  const full = await (await get(path + '?layers=16&metric=gdp')).arrayBuffer()
  const { militaryMarkers, regionValues } = await tasks.json(full)
  const buffers = await Promise.all(['/maps/atlas.json', '/maps/places.geojson', path + '/infrastructure']
    .map(async url => (await get(url)).arrayBuffer()))
  const geo = decodeGeo(buffers)
  const { places, sites } = geo
  const metrics = Object.entries(regionValues)
  const queries = ['p', 'pr', 'prah', 'Praha', 'Brno', 'letiště', 'CZ-10', 'Kodaň', 'airport', 'zzzx']
  const rows = []
  const start = now()
  const worker = new Worker(import.meta.url, { type: 'module' })
  // One outstanding request at a time, no other page activity during the measurements.
  function send(name, input, transfer = []) {
    return new Promise((resolve, reject) => {
      worker.onerror = e => reject(Error(e.message))
      let post
      worker.onmessage = ({ data }) => resolve({ ...data, post })
      const before = now()
      worker.postMessage({ name, input }, transfer)
      post = now() - before
    })
  }
  await send('ping')
  const startup = now() - start
  async function compare(name, local, remote) {
    for (let i = -4; i < 30; i++) {
      const n = Math.abs(i)
      const measure = async fn => {
        const before = now()
        const response = await fn(n)
        return { ...response, elapsed: now() - before }
      }
      const main = () => measure(async i => ({ result: await local(i) }))
      const other = () => measure(remote)
      let a, b
      if (n % 2) { b = await other(); a = await main() }
      else { a = await main(); b = await other() }
      if (JSON.stringify(a.result) !== JSON.stringify(b.result)) throw Error('Result mismatch: ' + name)
      if (i >= 0) rows.push({ name, i, local: a.elapsed, remote: b.elapsed, work: b.work, post: b.post })
    }
  }
  try {
    await compare('index', () => index(geo), () => send('index', geo))
    const verifyIndex = async () => {
      if (JSON.stringify(entries) !== JSON.stringify((await send('keys')).result)) throw Error('Index mismatch')
    }
    await verifyIndex()
    // Alternative ownership model: the index builder consumes exclusive buffers, no full objects returned.
    const raw = Array.from({ length: 34 }, () => buffers.map(b => b.slice(0)))
    await compare('rawIndex', () => tasks.rawIndex(buffers), () => {
      const input = raw.pop()
      return send('rawIndex', input, input)
    })
    await verifyIndex()
    await compare('query', i => search(queries[i % queries.length]), i => send('search', queries[i % queries.length]))
    await compare('badges', () => tasks.badges(militaryMarkers), () => send('badges', militaryMarkers))
    // Include packing the input and rebuilding the id -> bin map used for rendering.
    await compare('colors', () => metrics.map(([id, value]) => [id, bin(value ?? NaN)]), async () => {
      const values = Float64Array.from(metrics, pair => pair[1] ?? NaN)
      const answer = await send('colors', values, [values.buffer])
      return { ...answer, result: metrics.map(([id], i) => [id, answer.result[i]]) }
    })
    for (const [name, data] of [['detail', patch], ['full', full]]) {
      const apply = obj => name === 'detail' ? mergeView(world, obj) : obj
      // Prepare independent buffers before timing. Each worker transfer detaches the sender's buffer.
      const inputs = Array.from({ length: 34 }, () => data.slice(0))
      await compare(name, async () => apply(await tasks.json(data)), async () => {
        const bytes = inputs.pop()
        const answer = await send('json', bytes, [bytes])
        return { ...answer, result: apply(answer.result) }
      })
    }
  } finally { worker.terminate() }
  return { startup, rows, counts: { geoBytes: buffers.reduce((sum, buf) => sum + buf.byteLength, 0), places: places.length, sites: sites.length, indexed: entries.length,
    regions: metrics.length, markers: militaryMarkers.length, detailBytes: patch.byteLength, fullBytes: full.byteLength } }
}
