import { useState } from 'react'
import { getErrorMessage } from '../../../shared/apiError'
import type {
  McpClient,
  McpClientCredential,
  McpClientRegistration,
  McpDiscoveryRun,
  McpInvocationHistory,
  McpServer,
  McpTool,
  McpToolInvocation,
} from '../../../shared/types'

interface McpGatewayPanelProps {
  canManage: boolean
  clients: McpClient[] | undefined
  discoveryHistory: McpDiscoveryRun[] | undefined
  invocationHistory: McpInvocationHistory[] | undefined
  onDiscoverServer: (serverId: string) => Promise<McpServer>
  onDisconnectServer: (serverId: string) => Promise<McpServer>
  onInvokeTool: (request: {
    clientId: string
    clientSecret: string
    toolName: string
    arguments: Record<string, unknown>
  }) => Promise<McpToolInvocation>
  onRegisterClient: (payload: {
    name: string
    displayName: string
    allowedScopes: string
  }) => Promise<McpClientRegistration>
  onRegisterServer: (payload: {
    name: string
    baseUrl: string
    transportType: string
    authType: 'none' | 'bearer'
    bearerToken?: string
  }) => Promise<McpServer>
  onRevokeClient: (clientId: string) => Promise<void>
  onRotateClientCredential: (clientId: string) => Promise<McpClientCredential>
  onUpdateToolPolicy: (payload: {
    toolId: string
    enabled: boolean
    riskLevel: string
  }) => Promise<McpTool>
  servers: McpServer[] | undefined
  tools: McpTool[] | undefined
  workspaceAvailable: boolean
  workspaceId: string | null
}

export function McpGatewayPanel({
  canManage,
  clients,
  discoveryHistory,
  invocationHistory,
  onDiscoverServer,
  onDisconnectServer,
  onInvokeTool,
  onRegisterClient,
  onRegisterServer,
  onRevokeClient,
  onRotateClientCredential,
  onUpdateToolPolicy,
  servers,
  tools,
  workspaceAvailable,
  workspaceId,
}: McpGatewayPanelProps) {
  const [serverName, setServerName] = useState('')
  const [serverUrl, setServerUrl] = useState('')
  const [serverAuthType, setServerAuthType] = useState<'none' | 'bearer'>('none')
  const [serverBearerToken, setServerBearerToken] = useState('')
  const [clientName, setClientName] = useState('')
  const [displayName, setDisplayName] = useState('')
  const [selectedClientId, setSelectedClientId] = useState('')
  const [clientSecret, setClientSecret] = useState('')
  const [selectedToolName, setSelectedToolName] = useState('')
  const [toolFilter, setToolFilter] = useState('')
  const [riskFilter, setRiskFilter] = useState('')
  const [argumentsText, setArgumentsText] = useState(
    workspaceId ? JSON.stringify({ workspaceId }, null, 2) : '{}',
  )
  const [credentialNotice, setCredentialNotice] = useState<McpClientCredential | McpClientRegistration | null>(null)
  const [invocation, setInvocation] = useState<McpToolInvocation | null>(null)
  const [actionError, setActionError] = useState<string | null>(null)
  const [busyAction, setBusyAction] = useState<string | null>(null)

  const filteredTools = (tools ?? []).filter((tool) =>
    tool.toolName.toLowerCase().includes(toolFilter.trim().toLowerCase()) &&
    (!riskFilter || tool.riskLevel === riskFilter),
  )
  const selectedTool = filteredTools.find((tool) => tool.toolName === selectedToolName) ?? filteredTools[0]

  if (!workspaceAvailable) {
    return <p className="empty-state">Create a workspace before adding MCP registrations.</p>
  }

  const runAction = async (action: string, callback: () => Promise<void>) => {
    setBusyAction(action)
    setActionError(null)
    try {
      await callback()
    } catch (error) {
      setActionError(getErrorMessage(error, 'The MCP action failed.'))
    } finally {
      setBusyAction(null)
    }
  }

  const submitServer = () => runAction('server', async () => {
    const url = new URL(serverUrl)
    if (url.protocol !== 'https:' && !(url.protocol === 'http:' && isLoopback(url.hostname))) {
      throw new Error('Use HTTPS for remote servers; HTTP is limited to loopback during development.')
    }
    if (url.username || url.password || url.search || url.hash) {
      throw new Error('Do not include credentials, query values, or fragments in a server URL.')
    }
    await onRegisterServer({
      name: serverName.trim(),
      baseUrl: url.toString(),
      transportType: 'streamable-http',
      authType: serverAuthType,
      bearerToken: serverAuthType === 'bearer' ? serverBearerToken : undefined,
    })
    setServerName('')
    setServerUrl('')
    setServerBearerToken('')
  })

  const submitClient = () => runAction('client', async () => {
    const client = await onRegisterClient({
      name: clientName.trim(),
      displayName: displayName.trim(),
      allowedScopes: 'workspace:read,tool:invoke',
    })
    setSelectedClientId(client.clientId)
    setClientSecret(client.secret)
    setCredentialNotice(client)
    setClientName('')
    setDisplayName('')
  })

  const rotateCredential = (clientId: string) => runAction(`rotate:${clientId}`, async () => {
    const credential = await onRotateClientCredential(clientId)
    setSelectedClientId(clientId)
    setClientSecret(credential.secret)
    setCredentialNotice(credential)
  })

  const revokeClient = (clientId: string) => runAction(`revoke:${clientId}`, async () => {
    await onRevokeClient(clientId)
    if (selectedClientId === clientId) {
      setSelectedClientId('')
      setClientSecret('')
    }
    if (credentialNotice?.clientId === clientId) {
      setCredentialNotice(null)
    }
  })

  const submitInvocation = () => runAction('invoke', async () => {
    if (!selectedTool) {
      throw new Error('Select an available tool before invoking it.')
    }
    if (!selectedClientId || !clientSecret) {
      throw new Error('Select a client and provide its active one-time secret.')
    }

    let argumentsValue: unknown
    try {
      argumentsValue = JSON.parse(argumentsText) as unknown
    } catch {
      throw new Error('Tool arguments must be valid JSON.')
    }
    if (!isRecord(argumentsValue)) {
      throw new Error('Tool arguments must be a JSON object.')
    }

    const validationError = validateArguments(selectedTool.inputSchema, argumentsValue)
    if (validationError) {
      throw new Error(validationError)
    }
    const result = await onInvokeTool({
      clientId: selectedClientId,
      clientSecret,
      toolName: selectedTool.toolName,
      arguments: argumentsValue,
    })
    setInvocation(result)
  })

  return (
    <section className="integration-list mb-4" aria-labelledby="mcp-heading">
      <h3 id="mcp-heading" className="mb-3">MCP gateway</h3>

      <div className="workspace-item mb-3">
        <div>
          <h4>Registered servers</h4>
          <p>{servers?.length ?? 0} server registrations. Registration does not imply a live connection.</p>
        </div>
      </div>
      {(servers ?? []).map((server) => (
        <article className="workspace-item mb-2" key={server.id}>
          <div>
            <h4>{server.name}</h4>
            <p className="mb-0">{server.transportType} · {server.status} · {server.baseUrl}</p>
            {server.lastError ? <p className="text-danger mb-0">{server.lastError}</p> : null}
          </div>
          {canManage ? (
            <div className="d-flex gap-2">
              <button
                type="button"
                className="btn btn-sm btn-outline-primary"
                disabled={busyAction !== null}
                onClick={() => void runAction(`discover:${server.id}`, async () => {
                  await onDiscoverServer(server.id)
                })}
              >
                {busyAction === `discover:${server.id}` ? 'Connecting…' : 'Connect / discover'}
              </button>
              {server.isEnabled ? (
                <button
                  type="button"
                  className="btn btn-sm btn-outline-secondary"
                  disabled={busyAction !== null}
                  onClick={() => void runAction(`disconnect:${server.id}`, async () => {
                    await onDisconnectServer(server.id)
                  })}
                >
                  Disconnect
                </button>
              ) : null}
            </div>
          ) : null}
        </article>
      ))}
      {canManage ? (
        <div className="mt-4">
          <h4>Recent discovery history</h4>
          {(discoveryHistory ?? []).length === 0 ? (
            <p className="empty-state">No recorded discovery runs.</p>
          ) : (
            (discoveryHistory ?? []).map((run) => (
              <article className="workspace-item mb-2" key={run.id}>
                <div>
                  <strong>{servers?.find((server) => server.id === run.serverId)?.name ?? run.serverId}</strong>
                  <p className="mb-0">
                    {run.succeeded ? 'Succeeded' : 'Failed'} · {run.discoveredToolCount} tools ·{' '}
                    {new Date(run.startedAtUtc).toLocaleString()}
                  </p>
                  {run.errorMessage ? <p className="text-danger mb-0">{run.errorMessage}</p> : null}
                </div>
              </article>
            ))
          )}
        </div>
      ) : null}
      {canManage ? (
        <form className="row g-2 mb-4" onSubmit={(event) => {
          event.preventDefault()
          void submitServer()
        }}>
          <div className="col-md-4">
            <label className="form-label" htmlFor="mcp-server-name">Server name</label>
            <input id="mcp-server-name" className="form-control" value={serverName} onChange={(event) => setServerName(event.currentTarget.value)} required maxLength={120} />
          </div>
          <div className="col-md-5">
            <label className="form-label" htmlFor="mcp-server-url">HTTPS server URL</label>
            <input id="mcp-server-url" className="form-control" type="url" value={serverUrl} onChange={(event) => setServerUrl(event.currentTarget.value)} required />
          </div>
          <div className="col-md-3 d-flex align-items-end">
            <label className="visually-hidden" htmlFor="mcp-server-auth">Server authentication</label>
            <select
              id="mcp-server-auth"
              className="form-select"
              value={serverAuthType}
              onChange={(event) => setServerAuthType(event.currentTarget.value as 'none' | 'bearer')}
            >
              <option value="none">No authentication</option>
              <option value="bearer">Bearer token</option>
            </select>
          </div>
          {serverAuthType === 'bearer' ? (
            <div className="col-md-9">
              <label className="form-label" htmlFor="mcp-server-token">Bearer token</label>
              <input
                id="mcp-server-token"
                className="form-control"
                type="password"
                autoComplete="new-password"
                value={serverBearerToken}
                onChange={(event) => setServerBearerToken(event.currentTarget.value)}
                required
              />
            </div>
          ) : null}
          <div className="col-md-3 d-flex align-items-end">
            <button type="submit" className="btn btn-sm btn-primary" disabled={busyAction !== null}>
              {busyAction === 'server' ? 'Registering…' : 'Register server'}
            </button>
          </div>
        </form>
      ) : null}

      <div className="workspace-item mb-3">
        <div>
          <h4>Authorized clients</h4>
          <p>{clients?.length ?? 0} client registrations</p>
        </div>
      </div>
      {(clients ?? []).map((client) => (
        <article className="workspace-item mb-2" key={client.id}>
          <div>
            <h4>{client.displayName ?? client.name}</h4>
            <p className="mb-0">{client.clientId} · {client.status} · {client.allowedScopes}</p>
          </div>
          {canManage ? (
            <div className="d-flex gap-2">
              <button type="button" className="btn btn-sm btn-outline-secondary" disabled={busyAction !== null || client.status !== 'Active'} onClick={() => void rotateCredential(client.clientId)}>
                Rotate secret
              </button>
              <button
                type="button"
                className="btn btn-sm btn-outline-danger"
                disabled={busyAction !== null || client.status !== 'Active'}
                onClick={() => {
                  if (window.confirm(`Revoke ${client.displayName ?? client.name}? Existing credentials will stop working.`)) {
                    void revokeClient(client.clientId)
                  }
                }}
              >
                Revoke
              </button>
            </div>
          ) : null}
        </article>
      ))}
      {canManage ? (
        <form className="row g-2 mb-4" onSubmit={(event) => {
          event.preventDefault()
          void submitClient()
        }}>
          <div className="col-md-4">
            <label className="form-label" htmlFor="mcp-client-name">Client name</label>
            <input id="mcp-client-name" className="form-control" value={clientName} onChange={(event) => setClientName(event.currentTarget.value)} required maxLength={120} />
          </div>
          <div className="col-md-5">
            <label className="form-label" htmlFor="mcp-client-display-name">Display name</label>
            <input id="mcp-client-display-name" className="form-control" value={displayName} onChange={(event) => setDisplayName(event.currentTarget.value)} maxLength={120} />
          </div>
          <div className="col-md-3 d-flex align-items-end">
            <button type="submit" className="btn btn-sm btn-outline-secondary" disabled={busyAction !== null}>
              {busyAction === 'client' ? 'Registering…' : 'Register client'}
            </button>
          </div>
        </form>
      ) : null}

      {credentialNotice ? (
        <div className="alert alert-warning" role="status">
          <strong>Copy this client secret now. It will not be shown again.</strong>
          <div><code>{credentialNotice.secret}</code></div>
        </div>
      ) : null}

      <h4>Tool Explorer</h4>
      <p>{tools?.length ?? 0} registered tools. Only enabled, authorized tools are shown.</p>
      <div className="row g-2 mb-3">
        <div className="col-md-6">
          <label className="form-label" htmlFor="mcp-tool-filter">Search tools</label>
          <input id="mcp-tool-filter" className="form-control" value={toolFilter} onChange={(event) => setToolFilter(event.currentTarget.value)} />
        </div>
        <div className="col-md-6">
          <label className="form-label" htmlFor="mcp-risk-filter">Risk filter</label>
          <select id="mcp-risk-filter" className="form-select" value={riskFilter} onChange={(event) => setRiskFilter(event.currentTarget.value)}>
            <option value="">All risk levels</option>
            <option value="ReadOnly">Read-only</option>
            <option value="LowRiskWrite">Low-risk write</option>
            <option value="SensitiveWrite">Sensitive write</option>
            <option value="Destructive">Destructive</option>
          </select>
        </div>
      </div>
      {filteredTools.map((tool) => (
        <button
          type="button"
          className={`workspace-item mb-2 w-100 text-start${tool.toolName === selectedTool?.toolName ? ' border-primary' : ''}`}
          key={tool.id}
          onClick={() => {
            setSelectedToolName(tool.toolName)
            setInvocation(null)
          }}
        >
          <span>
            <strong>{tool.toolName}</strong>
            <span className="d-block">{tool.description}</span>
          </span>
          <span className="badge text-bg-secondary">{tool.riskLevel}</span>
        </button>
      ))}
      {selectedTool ? (
        <div className="mt-3">
          <h5>{selectedTool.toolName}</h5>
          <p>Required permissions: {selectedTool.requiredPermissions || 'None specified'}</p>
          <p>Risk: {selectedTool.riskLevel} · {selectedTool.enabled ? 'Enabled' : 'Disabled'}</p>
          <details className="mb-2">
            <summary>Input schema</summary>
            <pre className="mt-2"><code>{formatSchema(selectedTool.inputSchema)}</code></pre>
          </details>
          {canManage ? (
            <ToolPolicyEditor
              key={`${selectedTool.id}:${selectedTool.riskLevel}:${selectedTool.enabled}`}
              initialRisk={selectedTool.riskLevel}
              initialEnabled={selectedTool.enabled}
              busy={busyAction !== null}
              onSave={(riskLevel, enabled) => void runAction(`policy:${selectedTool.id}`, async () => {
                await onUpdateToolPolicy({ toolId: selectedTool.id, enabled, riskLevel })
              })}
            />
          ) : null}
          <label className="form-label" htmlFor="mcp-client-select">Client</label>
          <select id="mcp-client-select" className="form-select mb-2" value={selectedClientId} onChange={(event) => {
            setSelectedClientId(event.currentTarget.value)
            setClientSecret('')
          }}>
            <option value="">Select an authorized client</option>
            {(clients ?? []).filter((client) => client.status === 'Active').map((client) => (
              <option value={client.clientId} key={client.id}>{client.displayName ?? client.name}</option>
            ))}
          </select>
          <label className="form-label" htmlFor="mcp-client-secret">Client secret</label>
          <input id="mcp-client-secret" className="form-control mb-2" type="password" autoComplete="off" value={clientSecret} onChange={(event) => setClientSecret(event.currentTarget.value)} />
          <label className="form-label" htmlFor="mcp-tool-arguments">JSON arguments</label>
          <textarea id="mcp-tool-arguments" className="form-control font-monospace mb-2" rows={6} value={argumentsText} onChange={(event) => setArgumentsText(event.currentTarget.value)} />
          <button
            type="button"
            className="btn btn-sm btn-primary"
            disabled={busyAction !== null || !selectedTool.enabled || selectedTool.riskLevel !== 'ReadOnly'}
            onClick={() => void submitInvocation()}
          >
            {busyAction === 'invoke' ? 'Invoking…' : 'Validate and invoke'}
          </button>
          {selectedTool.riskLevel !== 'ReadOnly' ? (
            <p className="text-secondary mt-2">Only read-only tools are currently invokable.</p>
          ) : null}
        </div>
      ) : <p className="empty-state">No tools match the current filters.</p>}

      {actionError ? <p className="text-danger mt-3" role="alert">{actionError}</p> : null}
      {invocation ? (
        <div className="mt-3">
          <h5>Invocation result</h5>
          <pre><code>{formatSchema(invocation.result)}</code></pre>
        </div>
      ) : null}
      {canManage ? (
        <div className="mt-4">
          <h4>Recent invocation history</h4>
          {(invocationHistory ?? []).length === 0 ? (
            <p className="empty-state">No recorded invocations.</p>
          ) : (
            (invocationHistory ?? []).map((item) => (
              <article className="workspace-item mb-2" key={item.id}>
                <div>
                  <strong>{item.toolName}</strong>
                  <p className="mb-0">
                    {item.succeeded ? 'Succeeded' : 'Failed'} · {item.riskLevel} ·{' '}
                    {new Date(item.startedAtUtc).toLocaleString()} · {item.durationMilliseconds} ms
                  </p>
                  {item.errorMessage ? <p className="text-danger mb-0">{item.errorMessage}</p> : null}
                </div>
              </article>
            ))
          )}
        </div>
      ) : null}
    </section>
  )
}

function isLoopback(hostname: string): boolean {
  const host = hostname.toLowerCase()
  return host === 'localhost' || host === '127.0.0.1' || host === '[::1]' || host === '::1'
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
}

function validateArguments(schemaText: string, value: Record<string, unknown>): string | null {
  let parsedSchema: unknown
  try {
    parsedSchema = JSON.parse(schemaText) as unknown
  } catch {
    return 'The registered tool has an invalid input schema.'
  }
  if (!isRecord(parsedSchema)) {
    return 'The registered tool schema must be a JSON object.'
  }

  if (parsedSchema.type === 'object' && !isRecord(value)) {
    return 'Tool arguments must match an object schema.'
  }
  const requiredProperties = parsedSchema.required
  if (requiredProperties !== undefined && !Array.isArray(requiredProperties)) {
    return 'The registered tool has an invalid required-property schema.'
  }
  for (const requiredProperty of requiredProperties ?? []) {
    if (typeof requiredProperty !== 'string') {
      return 'The registered tool has an invalid required-property schema.'
    }
    if (!(requiredProperty in value)) {
      return `The ${requiredProperty} argument is required.`
    }
  }
  const properties = parsedSchema.properties
  if (properties !== undefined && !isRecord(properties)) {
    return 'The registered tool has an invalid properties schema.'
  }
  for (const [property, definition] of Object.entries(properties ?? {})) {
    if (!isRecord(definition)) {
      return `The registered schema for ${property} is invalid.`
    }
    if (!(property in value) || typeof definition.type !== 'string') {
      continue
    }
    if (!matchesJsonType(value[property], definition.type)) {
      return `${property} must be a ${definition.type}.`
    }
  }
  return null
}

function matchesJsonType(value: unknown, type: string): boolean {
  if (type === 'null') return value === null
  if (type === 'array') return Array.isArray(value)
  if (type === 'object') return isRecord(value)
  if (type === 'integer') return typeof value === 'number' && Number.isInteger(value)
  if (type === 'number') return typeof value === 'number' && Number.isFinite(value)
  return typeof value === type
}

function formatSchema(value: string): string {
  try {
    return JSON.stringify(JSON.parse(value) as unknown, null, 2)
  } catch {
    return value
  }
}

const toolRiskOptions = [
  { value: 'ReadOnly', label: 'Read-only', hint: 'Runs immediately; no side effects.' },
  { value: 'LowRiskWrite', label: 'Low-risk write', hint: 'Changes data; runs only through an approved request.' },
  { value: 'SensitiveWrite', label: 'Sensitive write', hint: 'Changes important data; requires approval.' },
  { value: 'Destructive', label: 'Destructive', hint: 'Deletes or irreversibly changes data; requires approval.' },
] as const

/** Lets an administrator classify a discovered tool and enable or disable it. */
function ToolPolicyEditor({
  initialRisk,
  initialEnabled,
  busy,
  onSave,
}: {
  initialRisk: string
  initialEnabled: boolean
  busy: boolean
  onSave: (riskLevel: string, enabled: boolean) => void
}) {
  const [riskLevel, setRiskLevel] = useState(initialRisk)
  const [enabled, setEnabled] = useState(initialEnabled)
  const hint = toolRiskOptions.find((option) => option.value === riskLevel)?.hint
  const changed = riskLevel !== initialRisk || enabled !== initialEnabled

  return (
    <div className="workspace-cta mb-3">
      <p className="fw-semibold mb-2">Tool policy</p>
      <div className="row g-2 align-items-end">
        <div className="col-md-5">
          <label className="form-label" htmlFor="mcp-tool-risk">Risk classification</label>
          <select id="mcp-tool-risk" className="form-select form-select-sm" value={riskLevel} onChange={(event) => setRiskLevel(event.currentTarget.value)}>
            {toolRiskOptions.map((option) => (
              <option key={option.value} value={option.value}>{option.label}</option>
            ))}
          </select>
        </div>
        <div className="col-md-3">
          <div className="form-check mb-1">
            <input id="mcp-tool-enabled" className="form-check-input" type="checkbox" checked={enabled} onChange={(event) => setEnabled(event.currentTarget.checked)} />
            <label className="form-check-label" htmlFor="mcp-tool-enabled">Enabled</label>
          </div>
        </div>
        <div className="col-md-4">
          <button type="button" className="btn btn-sm btn-primary w-100" disabled={busy || !changed} onClick={() => onSave(riskLevel, enabled)}>
            Save tool policy
          </button>
        </div>
      </div>
      <p className="small text-secondary mt-2 mb-0">
        {hint} {riskLevel !== 'ReadOnly' ? 'Create a matching approval policy on the Approvals page first; write tools can only run after a reviewer approves the exact request.' : ''}
      </p>
    </div>
  )
}
