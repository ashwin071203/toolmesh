import React from 'react'
import { renderToStaticMarkup } from 'react-dom/server'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { IntegrationsPanel } from '../src/features/integrations/components/IntegrationsPanel'
import type { IntegrationProviderCatalog } from '../src/shared/types'

const catalog: IntegrationProviderCatalog[] = [
  { provider: 'GitHub', displayName: 'GitHub', isConfigured: true, requestedScopes: 'read:user' },
  { provider: 'Gmail', displayName: 'Gmail', isConfigured: false, requestedScopes: 'gmail.readonly' },
  { provider: 'GoogleDrive', displayName: 'Google Drive', isConfigured: true, requestedScopes: 'drive.metadata.readonly' },
  { provider: 'Slack', displayName: 'Slack', isConfigured: true, requestedScopes: 'users:read' },
  { provider: 'Notion', displayName: 'Notion', isConfigured: true, requestedScopes: 'Notion capabilities' },
]

function renderPanel() {
  return renderToStaticMarkup(
    React.createElement(IntegrationsPanel, {
      catalog,
      catalogError: null,
      integrations: [],
      isLoading: false,
      isConnecting: null,
      connectionError: null,
      actionError: null,
      canManage: true,
      onConnect: () => undefined,
      onDisconnect: () => undefined,
      onRefresh: () => undefined,
      workspaceAvailable: true,
    }),
  )
}

describe('integration provider panel', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
  })

  it('lists all providers and marks providers without credentials as requiring setup', () => {
    vi.stubGlobal('window', { location: { search: '' } })

    const markup = renderPanel()

    expect(markup).toContain('Google Drive')
    expect(markup).toContain('Slack')
    expect(markup).toContain('Notion')
    expect(markup).toContain('OAuth setup is required by the deployment administrator.')
    expect(markup).toContain('No integrations are connected to this workspace yet.')
  })

  it('shows callback status for the selected provider', () => {
    vi.stubGlobal('window', { location: { search: '?integration=GoogleDrive&status=connected' } })

    const markup = renderPanel()

    expect(markup).toContain('Google Drive connected successfully.')
  })
})
