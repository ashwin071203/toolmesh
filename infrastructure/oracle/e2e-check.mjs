// End-to-end functional check against a running ToolMesh deployment.
// Uses only Node.js built-ins (fetch, WebSocket, FormData), so it runs in a
// throwaway container on the server:
//
//   docker run --rm --network host -v "$PWD/infrastructure/oracle:/check:ro" \
//     node:24-alpine node /check/e2e-check.mjs https://<domain> run you+toolmesh-e2e@gmail.com
//
// Modes:
//   run <email>          register a fresh test account and exercise every feature;
//                        prints a JSON state line used by "persist".
//   persist <state-json> after a restart, sign in again and confirm the data is still there.
//
// Creates a clearly named test workspace ("E2E check ..."); it does not modify
// or delete any existing data.

const [, , baseUrl, mode = 'run', arg] = process.argv
if (!baseUrl) {
  console.error('Usage: node e2e-check.mjs <base-url> run <email> | persist <state-json>')
  process.exit(2)
}
if (process.env.E2E_INSECURE_TLS === '1') process.env.NODE_TLS_REJECT_UNAUTHORIZED = '0'

const results = []
const record = (name, passed, detail = '') => {
  results.push({ name, passed, detail })
  console.log(`${passed ? 'PASS' : 'FAIL'}  ${name}${detail ? ` — ${detail}` : ''}`)
}

async function api(path, { token, method = 'GET', body, form, headers = {}, expect = [200] } = {}) {
  const init = { method, headers: { ...headers } }
  if (token) init.headers.Authorization = `Bearer ${token}`
  if (form) init.body = form
  else if (body !== undefined) {
    init.headers['Content-Type'] = 'application/json'
    init.body = JSON.stringify(body)
  }
  const response = await fetch(new URL(path, baseUrl), init)
  const text = await response.text()
  let data
  try { data = text ? JSON.parse(text) : null } catch { data = text }
  if (!expect.includes(response.status)) {
    throw new Error(`${method} ${path} -> ${response.status}: ${typeof data === 'string' ? data.slice(0, 300) : JSON.stringify(data).slice(0, 300)}`)
  }
  return { status: response.status, data, headers: response.headers }
}

async function step(name, fn) {
  const started = Date.now()
  try {
    const detail = await fn()
    record(name, true, `${detail ?? ''}${detail ? ', ' : ''}${((Date.now() - started) / 1000).toFixed(1)}s`)
    return true
  } catch (error) {
    record(name, false, error.message)
    return false
  }
}

const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms))

// Minimal SignalR JSON-protocol client over WebSocket (what @microsoft/signalr does).
async function connectHub(token, workspaceId, onEvent) {
  const RS = '\u001e'
  const negotiate = await api('/hubs/agent-executions/negotiate?negotiateVersion=1', {
    token, method: 'POST', expect: [200],
  })
  const id = negotiate.data.connectionToken ?? negotiate.data.connectionId
  if (!negotiate.data.availableTransports?.some((t) => t.transport === 'WebSockets')) {
    throw new Error('Server did not offer the WebSockets transport')
  }
  const wsUrl = new URL('/hubs/agent-executions', baseUrl)
  wsUrl.protocol = wsUrl.protocol === 'https:' ? 'wss:' : 'ws:'
  wsUrl.searchParams.set('id', id)
  wsUrl.searchParams.set('access_token', token)
  const socket = new WebSocket(wsUrl)
  const pending = new Map()
  let handshakeDone
  const handshake = new Promise((resolve, reject) => { handshakeDone = { resolve, reject } })
  socket.addEventListener('open', () => socket.send(JSON.stringify({ protocol: 'json', version: 1 }) + RS))
  socket.addEventListener('error', () => handshakeDone.reject(new Error('WebSocket error')))
  socket.addEventListener('message', async (event) => {
    const raw = typeof event.data === 'string' ? event.data : await event.data.text()
    for (const frame of raw.split(RS).filter(Boolean)) {
      const message = JSON.parse(frame)
      if (message.type === undefined) {
        message.error ? handshakeDone.reject(new Error(message.error)) : handshakeDone.resolve()
      } else if (message.type === 1) {
        onEvent(message.target, message.arguments?.[0])
      } else if (message.type === 3) {
        const waiter = pending.get(message.invocationId)
        pending.delete(message.invocationId)
        message.error ? waiter?.reject(new Error(message.error)) : waiter?.resolve(message.result)
      } else if (message.type === 7) {
        handshakeDone.reject(new Error(`Hub closed: ${message.error ?? 'no reason'}`))
      }
    }
  })
  await Promise.race([handshake, sleep(15000).then(() => { throw new Error('SignalR handshake timed out') })])
  let invocation = 0
  const invoke = (target, ...args) => new Promise((resolve, reject) => {
    const invocationId = String(++invocation)
    pending.set(invocationId, { resolve, reject })
    socket.send(JSON.stringify({ type: 1, invocationId, target, arguments: args }) + RS)
  })
  await invoke('JoinWorkspace', workspaceId)
  return { close: () => socket.close() }
}

async function runChecks(email) {
  const password = `E2e-${crypto.randomUUID()}!aA1`
  const marker = `guitar-${Date.now().toString(36)}`
  const state = { email, password }
  let token, workspaceId, documentId, profileId

  await step('Frontend served over HTTPS', async () => {
    const response = await fetch(new URL('/', baseUrl))
    const html = await response.text()
    if (response.status !== 200 || !html.includes('<div id="root"')) throw new Error(`status ${response.status}`)
    const hsts = response.headers.get('strict-transport-security')
    return `HSTS ${hsts ? 'on' : 'missing'}`
  })

  await step('API readiness (PostgreSQL + Redis)', async () => {
    const { data } = await api('/api/v1/health/ready')
    if (data.status !== 'Healthy') throw new Error(JSON.stringify(data))
    return Object.keys(data.checks ?? {}).join(' + ')
  })

  if (!(await step('Register account', async () => {
    const { data } = await api('/api/v1/auth/register', {
      method: 'POST', body: { firstName: 'E2E', lastName: 'Check', email, password },
    })
    token = data.accessToken
    return data.user.email
  }))) return { state, ok: false }

  await step('Sign in', async () => {
    const { data, headers } = await api('/api/v1/auth/login', { method: 'POST', body: { email, password } })
    token = data.accessToken
    const cookie = headers.get('set-cookie') ?? ''
    return `refresh cookie ${/secure/i.test(cookie) ? 'Secure' : 'NOT secure'}${/httponly/i.test(cookie) ? ' HttpOnly' : ''}`
  })

  await step('Send verification email (SMTP)', async () => {
    const { status } = await api('/api/v1/auth/email-verification', { token, method: 'POST', expect: [200, 202, 204] })
    return `HTTP ${status}, check the inbox of ${email}`
  })

  await step('Create workspace', async () => {
    const { data } = await api('/api/v1/workspaces', {
      token, method: 'POST', body: { name: `E2E check ${new Date().toISOString().slice(0, 16)}`, description: 'Automated deployment check' },
    })
    workspaceId = data.id
    state.workspaceId = workspaceId
    return data.slug
  })

  await step('Upload document (MinIO storage)', async () => {
    const form = new FormData()
    const text = `Deployment check ${marker}.\nAshwin likes to play Guitar.\nThe release train ships every Tuesday at 10:00.\n`
    form.append('file', new Blob([text], { type: 'text/plain' }), `e2e-${marker}.txt`)
    form.append('category', 'General')
    form.append('isPrivate', 'false')
    const { data } = await api(`/api/v1/workspaces/${workspaceId}/knowledge/documents`, {
      token, method: 'POST', form, expect: [200, 201, 202],
    })
    documentId = data.id
    state.documentId = documentId
    return `${data.name} ${data.status}`
  })

  await step('Upload larger than 1 MB passes nginx', async () => {
    const form = new FormData()
    const line = `Filler line for upload-size check ${marker}.\n`
    form.append('file', new Blob([line.repeat(Math.ceil((1.5 * 1024 * 1024) / line.length))], { type: 'text/plain' }), `e2e-large-${marker}.txt`)
    form.append('category', 'Reference')
    form.append('isPrivate', 'false')
    const { data } = await api(`/api/v1/workspaces/${workspaceId}/knowledge/documents`, {
      token, method: 'POST', form, expect: [200, 201, 202],
    })
    // Delete it straight away: indexing ~1.5 MB of text keeps every CPU core
    // busy for minutes and would starve the chat model on a small server.
    await api(`/api/v1/workspaces/${workspaceId}/knowledge/documents/${data.id}`, { token, method: 'DELETE', expect: [200, 204] })
    return `${(data.sizeBytes / 1048576).toFixed(1)} MB accepted, then deleted`
  })

  await step('Background worker indexes document (embeddings)', async () => {
    for (let i = 0; i < 90; i++) {
      const { data } = await api(`/api/v1/workspaces/${workspaceId}/knowledge/documents`, { token })
      const document = data.find((d) => d.id === documentId)
      if (document?.status === 'Indexed') return 'status Indexed'
      if (document?.status === 'Failed') throw new Error(`indexing failed: ${document.processingError ?? 'unknown'}`)
      await sleep(4000)
    }
    throw new Error('not indexed after 6 minutes')
  })

  await step('Hybrid search (keyword + vector)', async () => {
    const { data } = await api(`/api/v1/workspaces/${workspaceId}/knowledge/search?query=${encodeURIComponent('what instrument does Ashwin play')}&limit=5`, { token })
    const hit = data.find((h) => JSON.stringify(h).toLowerCase().includes('guitar'))
    if (!hit) throw new Error(`no hit mentions guitar (${data.length} hits)`)
    return `${data.length} hits, top match contains "Guitar"`
  })

  await step('RAG answer from llama3.2 (Ollama)', async () => {
    const { data } = await api(`/api/v1/workspaces/${workspaceId}/knowledge/answers`, {
      token, method: 'POST', body: { question: 'What does Ashwin like to play?' },
    })
    if (!/guitar/i.test(data.answer)) throw new Error(`answer did not mention guitar: ${data.answer.slice(0, 200)}`)
    return `grounded=${data.isGrounded}, ${data.citations.length} citation(s): "${data.answer.replace(/\s+/g, ' ').slice(0, 90)}"`
  })

  await step('Create agent profile', async () => {
    const { data } = await api(`/api/v1/workspaces/${workspaceId}/agent-profiles`, {
      token, method: 'POST', expect: [200, 201],
      body: {
        name: 'E2E agent', description: 'Deployment check', instructions: 'Answer using authorized workspace knowledge.',
        modelProvider: 'ollama', modelName: 'llama3.2', temperature: 0.2, maximumTokens: 512,
        maximumToolCalls: 4, maximumIterations: 4, executionTimeoutSeconds: 300, isEnabled: true,
        allowedToolNames: [], allowedKnowledgeSourceIds: null,
      },
    })
    profileId = data.id
    return data.name
  })

  await step('Agent run with live SignalR updates (WebSocket)', async () => {
    const events = { ExecutionUpdated: 0, AssistantResponseChunk: 0 }
    const hub = await connectHub(token, workspaceId, (target) => { events[target] = (events[target] ?? 0) + 1 })
    try {
      const { data: conversation } = await api(`/api/v1/workspaces/${workspaceId}/agent-conversations`, {
        token, method: 'POST', body: { agentProfileId: profileId, title: 'E2E' }, expect: [200, 201],
      })
      const conversationId = conversation.conversation.id
      const { data } = await api(`/api/v1/workspaces/${workspaceId}/agent-conversations/${conversationId}/messages`, {
        token, method: 'POST', body: { content: 'What does Ashwin like to play?' }, expect: [200, 201, 202],
      })
      let detail = data
      for (let i = 0; i < 100 && ['Pending', 'Planning', 'Running'].includes(detail.executions.at(-1)?.status); i++) {
        await sleep(3000)
        detail = (await api(`/api/v1/workspaces/${workspaceId}/agent-conversations/${conversationId}`, { token })).data
      }
      const execution = detail.executions.at(-1)
      const reply = [...detail.messages].reverse().find((m) => m.role.toLowerCase() === 'assistant')
      await sleep(1000)
      if (execution?.status !== 'Completed') throw new Error(`execution ${execution?.status ?? 'missing'} ${execution?.errorCode ?? ''}`)
      if (events.ExecutionUpdated + events.AssistantResponseChunk === 0) throw new Error('no SignalR events received')
      return `${execution.steps.length} step(s), ${events.ExecutionUpdated} ExecutionUpdated + ${events.AssistantResponseChunk} chunk events; reply mentions guitar: ${/guitar/i.test(reply?.content ?? '')}`
    } finally {
      hub.close()
    }
  })

  let client
  await step('MCP gateway: register client', async () => {
    const { data } = await api(`/api/v1/mcp/workspaces/${workspaceId}/clients`, {
      token, method: 'POST', body: { name: `e2e-${marker}`, displayName: 'E2E client' }, expect: [200, 201],
    })
    client = data
    return `${data.clientId} scopes "${data.allowedScopes}"`
  })

  await step('MCP endpoint rejects missing credentials', async () => {
    const response = await fetch(new URL('/mcp', baseUrl), {
      method: 'POST', headers: { 'Content-Type': 'application/json', Accept: 'application/json, text/event-stream' },
      body: JSON.stringify({ jsonrpc: '2.0', id: 1, method: 'tools/list' }),
    })
    if (response.status !== 401) throw new Error(`expected 401, got ${response.status}`)
    return 'HTTP 401'
  })

  await step('MCP endpoint: initialize + tools/list with client credentials', async () => {
    const auth = `Basic ${Buffer.from(`${client.clientId}:${client.secret}`).toString('base64')}`
    const call = async (body) => {
      const response = await fetch(new URL('/mcp', baseUrl), {
        method: 'POST',
        headers: { Authorization: auth, 'Content-Type': 'application/json', Accept: 'application/json, text/event-stream' },
        body: JSON.stringify(body),
      })
      const text = await response.text()
      if (response.status !== 200) throw new Error(`HTTP ${response.status}: ${text.slice(0, 200)}`)
      const json = text.includes('data:') ? JSON.parse(text.split('\n').find((l) => l.startsWith('data:')).slice(5)) : JSON.parse(text)
      if (json.error) throw new Error(JSON.stringify(json.error))
      return json.result
    }
    const init = await call({ jsonrpc: '2.0', id: 1, method: 'initialize', params: { protocolVersion: '2025-03-26', capabilities: {}, clientInfo: { name: 'e2e', version: '1' } } })
    const tools = await call({ jsonrpc: '2.0', id: 2, method: 'tools/list', params: {} })
    return `server "${init.serverInfo?.name}", ${tools.tools.length} tool(s) exposed`
  })

  console.log(`STATE ${JSON.stringify(state)}`)
  return { state, ok: results.every((r) => r.passed) }
}

async function persistChecks(state) {
  let token
  await step('Sign in after restart', async () => {
    const { data } = await api('/api/v1/auth/login', { method: 'POST', body: { email: state.email, password: state.password } })
    token = data.accessToken
  })
  await step('Workspace and document survived restart', async () => {
    const { data } = await api(`/api/v1/workspaces/${state.workspaceId}/knowledge/documents`, { token })
    const document = data.find((d) => d.id === state.documentId)
    if (!document) throw new Error('document missing')
    return `${document.name} still ${document.status}`
  })
  await step('Vectors survived restart (search)', async () => {
    const { data } = await api(`/api/v1/workspaces/${state.workspaceId}/knowledge/search?query=guitar&limit=5`, { token })
    if (!data.length) throw new Error('no search hits')
    return `${data.length} hits`
  })
  return { ok: results.every((r) => r.passed) }
}

const outcome = mode === 'persist'
  ? await persistChecks(JSON.parse(arg))
  : await runChecks(arg ?? `e2e-${Date.now()}@example.com`)
const failed = results.filter((r) => !r.passed).length
console.log(`\n${results.length - failed}/${results.length} checks passed`)
process.exit(outcome.ok ? 0 : 1)
