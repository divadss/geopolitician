import { createHash, randomUUID } from 'node:crypto'
import { createServer } from 'node:http'

// The directory test changes the reader's balance on the shared server.
// Purchases need a separate player with only the opening daily grant.
const actors = new Map([
  ['admin', 'Test Administrator'],
  ['reader', 'Test Player'],
  ['spender', 'Test Purchaser'],
])

export async function identityFixture(appAddress) {
  const callback = appAddress + '/signin-localtest'
  const codes = new Map()
  const tokens = new Map()
  const server = createServer(async (request, response) => {
    const url = new URL(request.url, 'http://127.0.0.1')
    const query = url.searchParams
    const json = (status, data) => {
      response.writeHead(status, { 'Content-Type': 'application/json' })
      response.end(JSON.stringify(data))
    }

    if (url.pathname === '/authorize' && request.method === 'GET') {
      if (query.get('redirect_uri') !== callback || query.get('client_id') !== 'worldsim-tests' ||
          query.get('code_challenge_method') !== 'S256' || !query.has('state') || !query.has('code_challenge')) {
        return json(400, { error: 'invalid_request' })
      }
      const actor = query.get('actor') ?? 'admin'
      if (!actors.has(actor)) return json(400, { error: 'invalid_actor' })
      const code = randomUUID()
      codes.set(code, { actor, challenge: query.get('code_challenge') })
      const redirect = new URL(callback)
      redirect.searchParams.set('code', code)
      redirect.searchParams.set('state', query.get('state'))
      response.writeHead(302, { Location: redirect.href })
      return response.end()
    }

    if (url.pathname === '/token' && request.method === 'POST') {
      let body = ''
      for await (const chunk of request) body += chunk
      const form = new URLSearchParams(body)
      const entry = codes.get(form.get('code'))
      codes.delete(form.get('code'))
      const challenge = createHash('sha256').update(form.get('code_verifier') ?? '').digest('base64url')
      if (!entry || entry.challenge !== challenge || form.get('redirect_uri') !== callback ||
          form.get('client_id') !== 'worldsim-tests' || form.get('client_secret') !== 'worldsim-test-fixture') {
        return json(400, { error: 'invalid_grant' })
      }
      const token = randomUUID()
      tokens.set(token, entry.actor)
      return json(200, { access_token: token, token_type: 'Bearer' })
    }

    if (url.pathname === '/profile' && request.method === 'GET') {
      const token = request.headers.authorization?.replace(/^Bearer /, '')
      const actor = tokens.get(token)
      tokens.delete(token)
      if (!actor) return json(401, { error: 'invalid_token' })
      return json(200, { sub: 'test-' + actor, name: actors.get(actor) })
    }
    return json(404, { error: 'not_found' })
  })

  await new Promise((resolve, reject) => {
    server.once('error', reject)
    server.listen(0, '127.0.0.1', resolve)
  })
  return {
    address: 'http://127.0.0.1:' + server.address().port,
    close: () => new Promise(resolve => server.close(resolve)),
  }
}

export async function fixtureSignIn(request, actor = 'admin') {
  const challenge = await request.get('/api/v1/session/sign-in/LocalTest', { maxRedirects: 0 })
  if (challenge.status() !== 302) throw new Error('Sign-in challenge failed with HTTP ' + challenge.status())
  const url = new URL(challenge.headers().location)
  url.searchParams.set('actor', actor)
  const result = await request.get(url.href)
  if (!result.ok() || new URL(result.url()).searchParams.has('signIn')) throw new Error('Fixture sign-in failed.')
}
