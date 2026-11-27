import type { IntegrationConnection, IntegrationProviderCatalog } from '../../../shared/types'

interface IntegrationsPanelProps {
  catalog: IntegrationProviderCatalog[] | undefined
  catalogError: string | null
  integrations: IntegrationConnection[] | undefined
  isLoading: boolean
  isConnecting: string | null
  connectionError: string | null
  actionError: string | null
  canManage: boolean
  onConnect: (provider: string) => void
  onDisconnect: (connectionId: string) => void
  onRefresh: (connectionId: string) => void
  workspaceAvailable: boolean
}

export function IntegrationsPanel({
  catalog,
  catalogError,
  integrations,
  isLoading,
  isConnecting,
  connectionError,
  actionError,
  canManage,
  onConnect,
  onDisconnect,
  onRefresh,
  workspaceAvailable,
}: IntegrationsPanelProps) {
  const callback = new URLSearchParams(window.location.search)
  const callbackStatus = callback.get('status')
  const callbackProvider = callback.get('integration')
  const callbackName = catalog?.find(
    (provider) => provider.provider.toLowerCase() === callbackProvider?.toLowerCase(),
  )?.displayName ?? callbackProvider

  return workspaceAvailable ? (
    <div className="integration-list mb-4">
      <h3 className="mb-3">Integrations</h3>
      {callbackProvider && callbackStatus === 'connected' ? (
        <p className="alert alert-success" role="status">{callbackName} connected successfully.</p>
      ) : callbackProvider && callbackStatus === 'denied' ? (
        <p className="alert alert-warning" role="status">{callbackName} authorization was cancelled.</p>
      ) : callbackProvider && callbackStatus === 'failed' ? (
        <p className="alert alert-danger" role="alert">
          {callbackName} authorization could not be completed.{' '}
          {callback.get('message') ?? 'Try again.'}
        </p>
      ) : null}
      {connectionError ? <p className="alert alert-danger" role="alert">{connectionError}</p> : null}
      {actionError ? <p className="alert alert-danger" role="alert">{actionError}</p> : null}
      {catalogError ? <p className="alert alert-danger" role="alert">Integration catalog could not be loaded: {catalogError}</p> : null}
      <h4>Available providers</h4>
      {catalog?.map((provider) => (
        <div key={provider.provider} className="workspace-item">
          <div>
            <h5>{provider.displayName}</h5>
            <small>Requested access: {provider.requestedScopes}</small>
            {!provider.isConfigured ? (
              <small className="d-block text-body-secondary">OAuth setup is required by the deployment administrator.</small>
            ) : null}
          </div>
          {canManage ? (
            <button
              type="button"
              className="btn btn-sm btn-primary"
              onClick={() => onConnect(provider.provider)}
              disabled={!provider.isConfigured || isConnecting !== null}
            >
              {isConnecting === provider.provider ? 'Opening…' : 'Connect'}
            </button>
          ) : null}
        </div>
      ))}
      {!catalog?.length && !catalogError ? <p className="empty-state">Loading provider catalog…</p> : null}
      <h4 className="mt-4">Connected integrations</h4>
      {isLoading ? (
        <p className="empty-state">Loading integrations…</p>
      ) : integrations && integrations.length > 0 ? (
        integrations.map((integration) => (
          <div key={integration.id} className="workspace-item">
            <div>
              <h4>{integration.displayName}</h4>
              <p>{integration.provider}</p>
              <small>{integration.status}</small>
              {integration.accessTokenExpiresAtUtc ? (
                <small className="d-block">
                  Access token expires {new Date(integration.accessTokenExpiresAtUtc).toLocaleString()}
                </small>
              ) : null}
            </div>
            {canManage ? (
              <div className="d-flex gap-2">
                <button
                  type="button"
                  className="btn btn-sm btn-outline-secondary"
                  onClick={() => onRefresh(integration.id)}
                >
                  Refresh
                </button>
                <button
                  type="button"
                  className="btn btn-sm btn-outline-danger"
                  onClick={() => onDisconnect(integration.id)}
                >
                  Remove
                </button>
              </div>
            ) : null}
          </div>
        ))
      ) : (
        <div className="workspace-cta">
          <p>No integrations are connected to this workspace yet.</p>
        </div>
      )}
    </div>
  ) : (
    <p className="empty-state">Create a workspace before adding integrations.</p>
  )
}
