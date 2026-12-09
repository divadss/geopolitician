import { spawn } from 'node:child_process'
import { randomUUID } from 'node:crypto'
import { rm } from 'node:fs/promises'
import path from 'node:path'
import { setTimeout } from 'node:timers/promises'
import { fileURLToPath } from 'node:url'

export default async function startServer(config) {
  const root = fileURLToPath(new URL('../../', import.meta.url))
  const address = config.projects[0].use.baseURL
  const database = path.join(root, '.local', 'browser-' + randomUUID() + '.db')
  const child = spawn('dotnet', [
    process.env.WORLDSIM_TEST_SERVER ?? 'src/WorldSim.Server/bin/Release/net11.0/WorldSim.Server.dll',
    '--Database', database, '--urls', address,
  ], { cwd: root, stdio: ['ignore', 'pipe', 'pipe'], windowsHide: true })

  let output = ''
  let launchError
  child.stdout.on('data', chunk => { output = (output + chunk).slice(-4096) })
  child.stderr.on('data', chunk => { output = (output + chunk).slice(-4096) })
  child.on('error', error => { launchError = error })
  const closed = new Promise(resolve => child.once('close', resolve))

  async function stop() {
    if (child.exitCode === null && child.signalCode === null) child.kill()
    await closed
    await Promise.all(['', '-wal', '-shm', '.lock'].map(suffix => rm(database + suffix, { force: true })))
  }

  try {
    const deadline = Date.now() + 20000
    while (Date.now() < deadline) {
      if (launchError || child.exitCode !== null) {
        throw new Error('The local test server exited before startup. ' + (launchError ?? output))
      }
      // Wait for this process to bind, so an unrelated service cannot satisfy readiness.
      if (output.includes('Now listening on: ' + address)) {
        const response = await fetch(address + '/api/v1/worlds').catch(() => undefined)
        if (response?.ok) return stop
      }
      await setTimeout(100)
    }
    throw new Error('The local test server did not start. ' + output)
  } catch (error) {
    await stop()
    throw error
  }
}
