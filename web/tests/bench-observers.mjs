// Run from web after a Release build. Always launch a disposable loopback world.
import { randomUUID } from 'node:crypto'
import { Agent, get } from 'node:http'
import { join } from 'node:path'
import { tmpdir } from 'node:os'
import { setTimeout as delay } from 'node:timers/promises'
import { request } from '@playwright/test'
import { HubConnectionBuilder, HttpTransportType, LogLevel } from '@microsoft/signalr'
import startServer from './start-server.mjs'

const baseURL = 'http://127.0.0.1:5098'
const storageState = join(tmpdir(), 'observers-' + randomUUID() + '.json')
const stop = await startServer({ projects: [{ use: { baseURL, storageState } }] })
const scenario = 'world-2000'
const path = '/api/v1/worlds/' + scenario
const url = baseURL + path + '?layers=16'
const agent = new Agent({ keepAlive: true, maxSockets: 1000, maxFreeSockets: 1000 })
const subscribers = []
let admin

async function connect() {
  const hub = new HubConnectionBuilder()
    .withUrl(baseURL + '/live', { skipNegotiation: true, transport: HttpTransportType.WebSockets })
    .configureLogging(LogLevel.Error).build()
  const observer = { hub, updates: 0 }
  subscribers.push(observer)
  hub.on('updated', id => { if (id === scenario) observer.updates++ })
  await hub.start()
  await hub.invoke('Watch', scenario)
}

async function wave(token, status) {
  const start = performance.now()
  const responses = await Promise.all(subscribers.map(() => new Promise((resolve, reject) => {
    const req = get(url + '&since=' + token, { agent, headers: { 'Accept-Encoding': 'gzip' } }, res => {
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
  console.log({ observers: n, status, p50ms: percentile(.5), p95ms: percentile(.95), bytes })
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
  let token = (await admin.get(url)).headers()['x-view']
  if (!token) throw new Error('No baseline')
  for (const count of [100, 500, 1000]) {
    while (subscribers.length < count) await Promise.all(Array.from({ length: 50 }, connect))
    await wave(token, 304)
    const before = await stats()
    await command('step')
    const deadline = performance.now() + 10000
    while (subscribers.some(s => s.updates === 0) && performance.now() < deadline) await delay(10)
    if (subscribers.some(s => s.updates !== 1)) throw new Error('Missed or duplicate notification')
    for (const client of subscribers) client.updates = 0
    token = await wave(token, 200)
    const after = await stats()
    if (after.patches - before.patches !== count || after.failures || after.connected !== count) throw new Error('Unexpected server counters')
  }
} finally {
  agent.destroy()
  await Promise.allSettled(subscribers.map(s => s.hub.stop()))
  await admin?.dispose()
  await stop()
}
