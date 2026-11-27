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
import { apiClient } from '../../../shared/apiClient'

export async function listMcpServers(token: string, workspaceId: string): Promise<McpServer[]> {
  const response = await apiClient.get<McpServer[]>(`/api/v1/mcp/workspaces/${workspaceId}/servers`, {
    headers: { Authorization: `Bearer ${token}` },
  })
  return response.data
}

export async function registerMcpServer(
  token: string,
  workspaceId: string,
  payload: {
    name: string
    baseUrl: string
    transportType: string
    authType: 'none' | 'bearer'
    bearerToken?: string
  },
): Promise<McpServer> {
  const response = await apiClient.post<McpServer>(`/api/v1/mcp/workspaces/${workspaceId}/servers`, payload, {
    headers: { Authorization: `Bearer ${token}` },
  })
  return response.data
}

export async function discoverMcpServer(
  token: string,
  workspaceId: string,
  serverId: string,
): Promise<McpServer> {
  const response = await apiClient.post<McpServer>(
    `/api/v1/mcp/workspaces/${workspaceId}/servers/${serverId}/discover`,
    {},
    { headers: { Authorization: `Bearer ${token}` } },
  )
  return response.data
}

export async function disconnectMcpServer(
  token: string,
  workspaceId: string,
  serverId: string,
): Promise<McpServer> {
  const response = await apiClient.post<McpServer>(
    `/api/v1/mcp/workspaces/${workspaceId}/servers/${serverId}/disconnect`,
    {},
    { headers: { Authorization: `Bearer ${token}` } },
  )
  return response.data
}

export async function listMcpClients(token: string, workspaceId: string): Promise<McpClient[]> {
  const response = await apiClient.get<McpClient[]>(`/api/v1/mcp/workspaces/${workspaceId}/clients`, {
    headers: { Authorization: `Bearer ${token}` },
  })
  return response.data
}

export async function registerMcpClient(
  token: string,
  workspaceId: string,
  payload: { name: string; displayName?: string; allowedScopes?: string },
): Promise<McpClientRegistration> {
  const response = await apiClient.post<McpClientRegistration>(`/api/v1/mcp/workspaces/${workspaceId}/clients`, payload, {
    headers: { Authorization: `Bearer ${token}` },
  })
  return response.data
}

export async function rotateMcpClientCredential(
  token: string,
  workspaceId: string,
  clientId: string,
): Promise<McpClientCredential> {
  const response = await apiClient.post<McpClientCredential>(
    `/api/v1/mcp/workspaces/${workspaceId}/clients/${clientId}/credentials/rotate`,
    {},
    { headers: { Authorization: `Bearer ${token}` } },
  )
  return response.data
}

export async function revokeMcpClient(
  token: string,
  workspaceId: string,
  clientId: string,
): Promise<void> {
  await apiClient.delete(`/api/v1/mcp/workspaces/${workspaceId}/clients/${clientId}`, {
    headers: { Authorization: `Bearer ${token}` },
  })
}

export async function listMcpTools(token: string, workspaceId: string): Promise<McpTool[]> {
  const response = await apiClient.get<McpTool[]>(`/api/v1/mcp/workspaces/${workspaceId}/tools`, {
    headers: { Authorization: `Bearer ${token}` },
  })
  return response.data
}

export async function updateMcpToolPolicy(
  token: string,
  workspaceId: string,
  toolId: string,
  payload: { enabled: boolean; riskLevel: string },
): Promise<McpTool> {
  const response = await apiClient.put<McpTool>(
    `/api/v1/mcp/workspaces/${workspaceId}/tools/${toolId}/policy`,
    payload,
    { headers: { Authorization: `Bearer ${token}` } },
  )
  return response.data
}

export async function listMcpInvocationHistory(
  token: string,
  workspaceId: string,
): Promise<McpInvocationHistory[]> {
  const response = await apiClient.get<McpInvocationHistory[]>(
    `/api/v1/mcp/workspaces/${workspaceId}/invocations`,
    { headers: { Authorization: `Bearer ${token}` } },
  )
  return response.data
}

export async function listMcpDiscoveryHistory(
  token: string,
  workspaceId: string,
): Promise<McpDiscoveryRun[]> {
  const response = await apiClient.get<McpDiscoveryRun[]>(
    `/api/v1/mcp/workspaces/${workspaceId}/discovery-runs`,
    { headers: { Authorization: `Bearer ${token}` } },
  )
  return response.data
}

export async function invokeMcpTool(
  token: string,
  workspaceId: string,
  clientId: string,
  toolName: string,
  clientSecret: string,
  toolArguments?: Record<string, unknown>,
): Promise<McpToolInvocation> {
  const response = await apiClient.post<McpToolInvocation>(
    `/api/v1/mcp/workspaces/${workspaceId}/clients/${clientId}/tools/${toolName}/invoke`,
    { clientSecret, arguments: toolArguments ?? {} },
    { headers: { Authorization: `Bearer ${token}` } },
  )
  return response.data
}
