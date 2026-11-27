import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import {
  discoverMcpServer,
  disconnectMcpServer,
  invokeMcpTool,
  listMcpDiscoveryHistory,
  listMcpClients,
  listMcpInvocationHistory,
  listMcpServers,
  listMcpTools,
  registerMcpClient,
  registerMcpServer,
  revokeMcpClient,
  rotateMcpClientCredential,
  updateMcpToolPolicy,
} from '../services/mcp'

export function useMcpDashboard(
  token: string | null,
  workspaceId: string | null,
  canManage: boolean,
) {
  const queryClient = useQueryClient()
  const queryKey = ['mcpServers', token, workspaceId]
  const clientsKey = ['mcpClients', token, workspaceId]
  const toolsKey = ['mcpTools', token, workspaceId]
  const historyKey = ['mcpInvocationHistory', token, workspaceId]
  const discoveryHistoryKey = ['mcpDiscoveryHistory', token, workspaceId]
  const servers = useQuery({
    queryKey,
    queryFn: () => listMcpServers(token ?? '', workspaceId ?? ''),
    enabled: Boolean(token && workspaceId),
  })
  const clients = useQuery({
    queryKey: clientsKey,
    queryFn: () => listMcpClients(token ?? '', workspaceId ?? ''),
    enabled: Boolean(token && workspaceId),
  })
  const tools = useQuery({
    queryKey: toolsKey,
    queryFn: () => listMcpTools(token ?? '', workspaceId ?? ''),
    enabled: Boolean(token && workspaceId),
  })
  const invocationHistory = useQuery({
    queryKey: historyKey,
    queryFn: () => listMcpInvocationHistory(token ?? '', workspaceId ?? ''),
    enabled: Boolean(token && workspaceId && canManage),
  })
  const discoveryHistory = useQuery({
    queryKey: discoveryHistoryKey,
    queryFn: () => listMcpDiscoveryHistory(token ?? '', workspaceId ?? ''),
    enabled: Boolean(token && workspaceId && canManage),
  })

  const registerServerMutation = useMutation({
    mutationFn: (payload: {
      name: string
      baseUrl: string
      transportType: string
      authType: 'none' | 'bearer'
      bearerToken?: string
    }) => registerMcpServer(token ?? '', workspaceId ?? '', payload),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey })
      await queryClient.invalidateQueries({ queryKey: toolsKey })
      await queryClient.invalidateQueries({ queryKey: ['approvals', 'tools'] })
      await queryClient.invalidateQueries({ queryKey: ['dashboard'] })
    },
  })
  const discoverServerMutation = useMutation({
    mutationFn: (serverId: string) =>
      discoverMcpServer(token ?? '', workspaceId ?? '', serverId),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey })
      await queryClient.invalidateQueries({ queryKey: toolsKey })
      await queryClient.invalidateQueries({ queryKey: ['approvals', 'tools'] })
      await queryClient.invalidateQueries({ queryKey: ['dashboard'] })
    },
  })
  const disconnectServerMutation = useMutation({
    mutationFn: (serverId: string) =>
      disconnectMcpServer(token ?? '', workspaceId ?? '', serverId),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey })
      await queryClient.invalidateQueries({ queryKey: toolsKey })
      await queryClient.invalidateQueries({ queryKey: ['approvals', 'tools'] })
      await queryClient.invalidateQueries({ queryKey: ['dashboard'] })
    },
  })
  const updateToolPolicyMutation = useMutation({
    mutationFn: ({ toolId, enabled, riskLevel }: { toolId: string; enabled: boolean; riskLevel: string }) =>
      updateMcpToolPolicy(token ?? '', workspaceId ?? '', toolId, { enabled, riskLevel }),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: toolsKey })
      await queryClient.invalidateQueries({ queryKey: ['approvals', 'tools'] })
      await queryClient.invalidateQueries({ queryKey: ['dashboard'] })
    },
  })
  const registerClientMutation = useMutation({
    mutationFn: ({ name, displayName }: { name: string; displayName?: string }) =>
      registerMcpClient(token ?? '', workspaceId ?? '', {
        name,
        displayName,
        allowedScopes: 'workspace:read,tool:invoke',
      }),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: clientsKey })
    },
  })
  const invokeToolMutation = useMutation({
    mutationFn: ({
      clientId,
      clientSecret,
      toolName,
      arguments: toolArguments,
    }: {
      clientId: string
      clientSecret: string
      toolName: string
      arguments: Record<string, unknown>
    }) =>
      invokeMcpTool(token ?? '', workspaceId ?? '', clientId, toolName, clientSecret, toolArguments),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: historyKey })
    },
  })
  const rotateCredentialMutation = useMutation({
    mutationFn: (clientId: string) =>
      rotateMcpClientCredential(token ?? '', workspaceId ?? '', clientId),
  })
  const revokeClientMutation = useMutation({
    mutationFn: (clientId: string) =>
      revokeMcpClient(token ?? '', workspaceId ?? '', clientId),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: clientsKey })
    },
  })

  return {
    clients: clients.data,
    discoverServer: (serverId: string) => discoverServerMutation.mutateAsync(serverId),
    disconnectServer: (serverId: string) => disconnectServerMutation.mutateAsync(serverId),
    discoveryHistory: discoveryHistory.data,
    invocationHistory: invocationHistory.data,
    invokeTool: (request: {
      clientId: string
      clientSecret: string
      toolName: string
      arguments: Record<string, unknown>
    }) => invokeToolMutation.mutateAsync(request),
    registerClient: (payload: { name: string; displayName?: string }) =>
      registerClientMutation.mutateAsync(payload),
    registerServer: (payload: {
      name: string
      baseUrl: string
      transportType: string
      authType: 'none' | 'bearer'
      bearerToken?: string
    }) =>
      registerServerMutation.mutateAsync(payload),
    revokeClient: (clientId: string) => revokeClientMutation.mutateAsync(clientId),
    rotateClientCredential: (clientId: string) =>
      rotateCredentialMutation.mutateAsync(clientId),
    servers: servers.data,
    tools: tools.data,
    updateToolPolicy: (payload: { toolId: string; enabled: boolean; riskLevel: string }) =>
      updateToolPolicyMutation.mutateAsync(payload),
  }
}
