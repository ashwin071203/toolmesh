import type { IntegrationConnection } from '../../../shared/types'
import type { IntegrationProviderCatalog } from '../../../shared/types'
import { apiClient } from '../../../shared/apiClient'

export async function listIntegrationCatalog(token: string): Promise<IntegrationProviderCatalog[]> {
  const { data } = await apiClient.get<IntegrationProviderCatalog[]>('/api/v1/integrations/catalog', {
    headers: {
      Authorization: `Bearer ${token}`,
    },
  })
  return data
}

export async function listIntegrations(token: string, workspaceId: string): Promise<IntegrationConnection[]> {
  const { data } = await apiClient.get<IntegrationConnection[]>(`/api/v1/integrations/${workspaceId}`, {
    headers: {
      Authorization: `Bearer ${token}`,
    },
  })
  return data
}

export async function beginIntegrationOAuth(token: string, workspaceId: string, provider: string): Promise<void> {
  const { data } = await apiClient.post<{ authorizationUrl: string }>(
    `/api/v1/integrations/${workspaceId}/${encodeURIComponent(provider)}/authorization`,
    null,
    {
      headers: {
        Authorization: `Bearer ${token}`,
      },
    },
  )

  window.location.assign(data.authorizationUrl)
}

export async function refreshIntegrationHealth(
  token: string,
  workspaceId: string,
  connectionId: string,
): Promise<IntegrationConnection> {
  const { data } = await apiClient.post<IntegrationConnection>(`/api/v1/integrations/${workspaceId}/${connectionId}/health`, null, {
    headers: {
      Authorization: `Bearer ${token}`,
    },
  })
  return data
}

export async function disconnectIntegration(token: string, workspaceId: string, connectionId: string): Promise<void> {
  await apiClient.delete(`/api/v1/integrations/${workspaceId}/${connectionId}`, {
    headers: {
      Authorization: `Bearer ${token}`,
    },
  })
}
