import { apiClient } from '../../../shared/apiClient'
import type {
  AgentConversationDetail,
  AgentConversationSummary,
  AgentProfile,
  AgentToolOption,
  SaveAgentProfileRequest,
} from '../../../shared/types'

export async function listAgentProfiles(
  token: string,
  workspaceId: string,
  signal?: AbortSignal,
): Promise<AgentProfile[]> {
  const response = await apiClient.get<AgentProfile[]>(
    `/api/v1/workspaces/${workspaceId}/agent-profiles`,
    { headers: { Authorization: `Bearer ${token}` }, signal },
  )
  return response.data
}

export async function saveAgentProfile(
  token: string,
  workspaceId: string,
  request: SaveAgentProfileRequest,
  profileId?: string,
): Promise<AgentProfile> {
  const response = await apiClient.request<AgentProfile>({
    method: profileId ? 'put' : 'post',
    url: `/api/v1/workspaces/${workspaceId}/agent-profiles${profileId ? `/${profileId}` : ''}`,
    data: request,
    headers: { Authorization: `Bearer ${token}` },
  })
  return response.data
}

export async function deleteAgentProfile(
  token: string,
  workspaceId: string,
  profileId: string,
): Promise<void> {
  await apiClient.delete(`/api/v1/workspaces/${workspaceId}/agent-profiles/${profileId}`, {
    headers: { Authorization: `Bearer ${token}` },
  })
}

export async function listAgentTools(
  token: string,
  workspaceId: string,
  signal?: AbortSignal,
): Promise<AgentToolOption[]> {
  const response = await apiClient.get<
    { toolName: string; description: string; inputSchema: string; riskLevel: string; enabled: boolean }[]
  >(`/api/v1/mcp/workspaces/${workspaceId}/tools`, {
    headers: { Authorization: `Bearer ${token}` },
    signal,
  })
  return response.data.map((tool) => ({
    toolName: tool.toolName,
    description: tool.description,
    inputSchema: tool.inputSchema,
    riskLevel: tool.riskLevel,
    enabled: tool.enabled,
  }))
}

export async function listAgentConversations(
  token: string,
  workspaceId: string,
  signal?: AbortSignal,
): Promise<AgentConversationSummary[]> {
  const response = await apiClient.get<AgentConversationSummary[]>(
    `/api/v1/workspaces/${workspaceId}/agent-conversations`,
    { headers: { Authorization: `Bearer ${token}` }, signal },
  )
  return response.data
}

export async function createAgentConversation(
  token: string,
  workspaceId: string,
  agentProfileId: string,
  title?: string,
): Promise<AgentConversationDetail> {
  const response = await apiClient.post<AgentConversationDetail>(
    `/api/v1/workspaces/${workspaceId}/agent-conversations`,
    { agentProfileId, title },
    { headers: { Authorization: `Bearer ${token}` } },
  )
  return response.data
}

export async function getAgentConversation(
  token: string,
  workspaceId: string,
  conversationId: string,
  signal?: AbortSignal,
): Promise<AgentConversationDetail> {
  const response = await apiClient.get<AgentConversationDetail>(
    `/api/v1/workspaces/${workspaceId}/agent-conversations/${conversationId}`,
    { headers: { Authorization: `Bearer ${token}` }, signal },
  )
  return response.data
}

export async function sendAgentMessage(
  token: string,
  workspaceId: string,
  conversationId: string,
  content: string,
  signal?: AbortSignal,
): Promise<AgentConversationDetail> {
  const response = await apiClient.post<AgentConversationDetail>(
    `/api/v1/workspaces/${workspaceId}/agent-conversations/${conversationId}/messages`,
    { content },
    { headers: { Authorization: `Bearer ${token}` }, signal },
  )
  return response.data
}

export async function resumeAgentExecution(
  token: string,
  workspaceId: string,
  conversationId: string,
  executionId: string,
): Promise<AgentConversationDetail> {
  const response = await apiClient.post<AgentConversationDetail>(
    `/api/v1/workspaces/${workspaceId}/agent-conversations/${conversationId}/executions/${executionId}/resume`,
    {},
    { headers: { Authorization: `Bearer ${token}` } },
  )
  return response.data
}

export async function deleteAgentConversation(
  token: string,
  workspaceId: string,
  conversationId: string,
): Promise<void> {
  await apiClient.delete(
    `/api/v1/workspaces/${workspaceId}/agent-conversations/${conversationId}`,
    { headers: { Authorization: `Bearer ${token}` } },
  )
}
