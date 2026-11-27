import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import {
  beginIntegrationOAuth,
  disconnectIntegration,
  listIntegrationCatalog,
  listIntegrations,
  refreshIntegrationHealth,
} from '../services/integrations'

export function useIntegrationDashboard(token: string | null, workspaceId: string | null) {
  const queryClient = useQueryClient()
  const integrationsKey = ['integrations', token, workspaceId]
  const catalog = useQuery({
    queryKey: ['integrationCatalog', token],
    queryFn: () => listIntegrationCatalog(token ?? ''),
    enabled: Boolean(token),
  })
  const integrations = useQuery({
    queryKey: integrationsKey,
    queryFn: () => listIntegrations(token ?? '', workspaceId ?? ''),
    enabled: Boolean(token && workspaceId),
  })
  const connectMutation = useMutation({
    mutationFn: (provider: string) =>
      beginIntegrationOAuth(token ?? '', workspaceId ?? '', provider),
  })
  const refreshMutation = useMutation({
    mutationFn: (connectionId: string) =>
      refreshIntegrationHealth(token ?? '', workspaceId ?? '', connectionId),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: integrationsKey })
    },
  })
  const disconnectMutation = useMutation({
    mutationFn: (connectionId: string) =>
      disconnectIntegration(token ?? '', workspaceId ?? '', connectionId),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: integrationsKey })
    },
  })

  return {
    actionError: refreshMutation.error?.message ?? disconnectMutation.error?.message ?? null,
    catalog: catalog.data,
    catalogError: catalog.error?.message ?? null,
    connect: (provider: string) => connectMutation.mutate(provider),
    connectError: connectMutation.error?.message ?? null,
    connectingProvider: connectMutation.isPending ? connectMutation.variables ?? null : null,
    disconnect: (connectionId: string) => disconnectMutation.mutate(connectionId),
    integrations: integrations.data,
    isLoading: integrations.isLoading,
    refresh: (connectionId: string) => refreshMutation.mutate(connectionId),
  }
}
