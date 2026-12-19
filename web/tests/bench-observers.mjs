// Run from web after a Release build. Always launch a disposable loopback world.
import { randomUUID } from 'node:crypto'
import { Agent, get } from 'node:http'
import { join } from 'node:path'
import { tmpdir } from 'node:os'
import { setTimeout as delay } from 'node:timers/promises'
import { request } from '@playwright/test'
import { HubConnectionBuilder, HttpTransportType, LogLevel } from '@microsoft/signalr'
import { MessagePackHubProtocol } from '@microsoft/signalr-protocol-msgpack'
import { readOverview } from '../src/live-view.ts'
import { deepStrictEqual } from 'node:assert'
import startServer from './start-server.mjs'

const baseURL = 'http://127.0.0.1:5098'
const storageState = join(tmpdir(), 'observers-' + randomUUID() + '.json')
const stop = await startServer({ projects: [{ use: { baseURL, storageState } }] })
const scenario = 'world-2000'
const path = '/api/v1/worlds/' + scenario
const push = process.argv.includes('--push')
const url = baseURL + path + '?layers=16&overview=true'
const agent = new Agent({ keepAlive: true, maxSockets: 1000, maxFreeSockets: 1000 })
const subscribers = []
// Keep the first two waves identical to --medium. Repeated waves advance
// successive days on the same 500 connections, including a 304 check each day.
const counts = process.argv.includes('--repeat-500') ? [100, 500, 500, 500, 500, 500]
  : process.argv.includes('--small') ? [50] : process.argv.includes('--medium') ? [100, 500] : [100, 500, 1000]
let admin

async function connect(baseline) {
  const builder = new HubConnectionBuilder()
    .withUrl(baseURL + '/live?fields=1', { skipNegotiation: true, transport: HttpTransportType.WebSockets })
    .configureLogging(LogLevel.Error)
  if (push) builder.withHubProtocol(new MessagePackHubProtocol())
  const hub = builder.build()
  const observer = { hub, updates: 0, ready: false }
  subscribers.push(observer)
  hub.on('updated', (id, token) => {
    if (id !== scenario) return
    // The initial token can reach different sockets on different event-loop turns.
    // As in the browser, it is not a change to the already loaded view.
    if (push && token === baseline) observer.ready = true
    else observer.updates++
  })
  hub.on('overview', (id, previous, token, progress, speed, bytes) => {
    if (id !== scenario) throw new Error('Wrong world')
    observer.received = performance.now()
    observer.patch = { previous, token, progress, speed, bytes }
    observer.updates++
  })
  await hub.start()
  await hub.invoke(push ? 'WatchOverview' : 'Watch', scenario)
}

async function wave(token, status, commandStarted, commandFinished) {
  const start = performance.now()
  const responses = await Promise.all(subscribers.map(() => new Promise((resolve, reject) => {
    const req = get(url + '&since=' + token, { agent, headers: { 'Accept-Encoding': 'gzip', 'X-Country-Fields': '1' } }, res => {
      let bytes = 0
      res.on('data', chunk => { bytes += chunk.length })
      res.on('error', reject)
      res.on('end', () => {
        if (res.statusCode !== status || !res.headers['x-view']) return reject(new Error('Unexpected HTTP ' + res.statusCode))
        resolve({ ms: performance.now() - start, bytes, token: res.headers['x-view'] })
      })
    })
    req.setTimeout(30000, () => req.destroy(new Error('Observer timed out')))
    req.on('error', reject)
  })))
  const n = responses.length
  const next = responses[0].token
  if (responses.some(row => row.token !== next) || (status === 304) !== (next === token)) throw new Error('Divergent views')
  responses.sort((a, b) => a.ms - b.ms)
  const percentile = p => Math.round(responses[Math.ceil(n * p) - 1].ms)
  const bytes = responses.reduce((sum, r) => sum + r.bytes, 0)
  const commandToP95ms = commandStarted == null ? undefined : Math.round(start - commandStarted + percentile(.95))
  const commandMs = commandStarted == null ? undefined : Math.round(commandFinished - commandStarted)
  const beforeWaveMs = commandStarted == null ? undefined : Math.round(start - commandStarted)
  console.log({ observers: n, status, p50ms: percentile(.5), p95ms: percentile(.95), commandMs, beforeWaveMs, commandToP95ms, bytes })
  return next
}

try {
  admin = await request.newContext({ baseURL, storageState, timeout: 90000 })
  const { csrfToken } = await (await admin.get('/api/v1/session')).json()
  async function command(kind) {
    const result = await admin.post(path + '/commands', {
      headers: { 'X-WorldSim-CSRF': csrfToken }, data: { id: randomUUID(), kind },
    })
    if (!result.ok()) throw new Error('Command failed ' + result.status())
  }
  async function stats() { return (await admin.get('/api/v1/admin/performance')).json() }
  if (!(await (await admin.get(path + '/clock')).json()).paused) await command('pause')
  await command('month')
  const first = await admin.get(url)
  let token = first.headers()['x-view']
  let frame = { token, url, world: await first.json() }
  if (!token) throw new Error('No baseline')
  for (const count of counts) {
    while (subscribers.length < count) await Promise.all(Array.from({ length: 50 }, () => connect(token)))
    if (push && token === first.headers()['x-view']) {
      const deadline = performance.now() + 15000
      while (!subscribers.some(s => s.ready) && performance.now() < deadline) await delay(10)
      if (!subscribers.some(s => s.ready)) throw new Error('Overview publisher did not start')
    }
    for (const observer of subscribers) observer.updates = 0
    await wave(token, 304)
    const before = await stats()
    const start = performance.now()
    await command('step')
    const commandFinished = performance.now()
    const deadline = performance.now() + 10000
    while (subscribers.some(s => s.updates === 0) && performance.now() < deadline) await delay(10)
    if (subscribers.some(s => s.updates !== 1)) {
      const missed = subscribers.filter(s => !s.updates).length
      const duplicates = subscribers.filter(s => s.updates > 1).length
      throw new Error(`Missed notifications for ${missed} observers, duplicates for ${duplicates}`)
    }
    for (const client of subscribers) client.updates = 0
    if (push) {
      const patch = subscribers[0].patch
      if (!patch || subscribers.some(s => s.patch?.token !== patch.token || s.patch?.previous !== token)) {
        throw new Error('Missing or divergent update')
      }
      const times = subscribers.map(s => s.received - start).sort((a, b) => a - b)
      const bytes = subscribers.reduce((sum, s) => sum + s.patch.bytes.length, 0)
      console.log({ observers: count, push: true, commandToP95ms: Math.round(times[Math.ceil(count * .95) - 1]), bytes })
      const merged = await readOverview(frame, patch)
      const full = await admin.get(url)
      if (!merged || full.headers()['x-view'] !== merged.token) throw new Error('Stale overview token')
      const world = await full.json()
      // The independent clock values can change between the two observations.
      deepStrictEqual({ ...merged.world, dayProgress: world.dayProgress, achievedSpeed: world.achievedSpeed }, world)
      frame = merged
      token = merged.token
      for (const s of subscribers) s.patch = undefined
    } else {
      token = await wave(token, 200, start, commandFinished)
    }
    const after = await stats()
    for (const phase of ['projection', 'patch']) {
      const samples = stats => stats.timings.find(t => t.name === phase)?.count ?? 0
      if (samples(after) - samples(before) !== 1) throw new Error('Expected one shared ' + phase)
    }
    if (after.patches - before.patches !== (push ? 0 : count) || after.failures || after.connected !== count) throw new Error('Unexpected server counters')
  }
} finally {
  agent.destroy()
  await Promise.allSettled(subscribers.map(s => s.hub.stop()))
  await admin?.dispose()
  await stop()
}
