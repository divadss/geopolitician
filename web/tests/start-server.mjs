import { spawn } from 'node:child_process'
import { randomUUID } from 'node:crypto'
import { rm } from 'node:fs/promises'
import path from 'node:path'
import { setTimeout } from 'node:timers/promises'
import { fileURLToPath } from 'node:url'
import { request } from '@playwright/test'
import { fixtureSignIn, identityFixture } from './identity-fixture.mjs'

export default async function startServer(config, prepareDatabase) {
  const root = fileURLToPath(new URL('../../', import.meta.url))
  const address = config.projects[0].use.baseURL
  const storageState = config.projects[0].use.storageState
  const database = path.join(process.env.WORLDSIM_TEST_TMP ?? path.join(root, '.local'), 'browser-' + randomUUID() + '.db')
  const creditUtc = '2026-12-26T11:00:00Z'
  if (prepareDatabase) await prepareDatabase(root, database, creditUtc)
  const identity = await identityFixture(address)
  const child = spawn('dotnet', [
    process.env.WORLDSIM_TEST_SERVER ?? 'src/WorldSim.Server/bin/Release/net11.0/WorldSim.Server.dll',
    '--Database', database, '--urls', address,
    '--Accounts:TestProviderUrl', identity.address,
    '--Accounts:TestCreditUtc', creditUtc,
    '--Accounts:Administrator:Provider', 'LocalTest', '--Accounts:Administrator:Subject', 'test-admin',
    '--Accounts:KeyDirectory', path.join(root, '.local', 'browser-keys'),
    ...['Google', 'Facebook', 'Microsoft', 'GitHub'].flatMap(provider => [
      '--Accounts:Providers:' + provider + ':ClientId', 'fixture-client',
      '--Accounts:Providers:' + provider + ':ClientSecret', 'fixture-secret',
    ]),
  ], {
    cwd: root, stdio: ['ignore', 'pipe', 'pipe'], windowsHide: true,
    env: { ...process.env, ASPNETCORE_ENVIRONMENT: 'Development', DOTNET_ENVIRONMENT: 'Development' },
  })

  let output = ''
  let launchError
  child.stdout.on('data', chunk => { output = (output + chunk).slice(-8192) })
  child.stderr.on('data', chunk => { output = (output + chunk).slice(-8192) })
  child.on('error', error => { launchError = error })
  const closed = new Promise(resolve => child.once('close', resolve))

  async function stop() {
    if (child.exitCode === null && child.signalCode === null) child.kill()
    await closed
    await Promise.all([identity.close(), rm(storageState, { force: true }),
      ...['', '-wal', '-shm', '.lock'].map(suffix => rm(database + suffix, { force: true }))])
  }

  try {
    const deadline = Date.now() + (Number(process.env.WORLDSIM_TEST_STARTUP_MS) || 60_000)
    while (Date.now() < deadline) {
      if (launchError || child.exitCode !== null || child.signalCode !== null) {
        throw new Error('The local test server exited before startup. ' + (launchError ?? output))
      }
      // Wait for this process to bind, so an unrelated service cannot satisfy readiness.
      if (output.includes('Now listening on: ' + address)) {
        const response = await fetch(address + '/api/v1/worlds').catch(() => undefined)
        if (response?.ok) {
          // A test starting its own isolated game can inherit the path to
          // the storage state it is about to create. Sign in from scratch.
          const admin = await request.newContext({ baseURL: address, storageState: { cookies: [], origins: [] } })
          try {
            await fixtureSignIn(admin)
            const signedIn = await (await admin.get('/api/v1/session')).json()
            if (!signedIn.isAdministrator || !signedIn.csrfToken) throw new Error('The test administrator is not signed in.')
            await admin.storageState({ path: storageState })
          } finally {
            await admin.dispose()
          }
          return stop
        }
      }
      await setTimeout(100)
    }
    throw new Error('The local test server did not start. ' + output)
  } catch (error) {
    await stop()
    throw new Error('Browser test setup failed.\n' + output, { cause: error })
  }
}
