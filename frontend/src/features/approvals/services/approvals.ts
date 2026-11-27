import { apiClient } from '../../../shared/apiClient'
import type {
  ApprovalPolicy,
  ApprovalRequest,
  CreateApprovalRequest,
  McpTool,
  SaveApprovalPolicyRequest,
} from '../../../shared/types'

export async function listApprovalPolicies(
  token: string,
  workspaceId: string,
  signal?: AbortSignal,
): Promise<ApprovalPolicy[]> {
  const response = await apiClient.get<ApprovalPolicy[]>(
    `/api/v1/workspaces/${workspaceId}/approvals/policies`,
    { headers: { Authorization: `Bearer ${token}` }, signal },
  )
  return response.data
}

export async function saveApprovalPolicy(
  token: string,
  workspaceId: string,
  request: SaveApprovalPolicyRequest,
): Promise<ApprovalPolicy> {
  const response = await apiClient.put<ApprovalPolicy>(
    `/api/v1/workspaces/${workspaceId}/approvals/policies`,
    request,
    { headers: { Authorization: `Bearer ${token}` } },
  )
  return response.data
}

export async function listApprovalRequests(
  token: string,
  workspaceId: string,
  signal?: AbortSignal,
): Promise<ApprovalRequest[]> {
  const response = await apiClient.get<ApprovalRequest[]>(
    `/api/v1/workspaces/${workspaceId}/approvals/requests`,
    { headers: { Authorization: `Bearer ${token}` }, signal },
  )
  return response.data
}

export async function createApprovalRequest(
  token: string,
  workspaceId: string,
  request: CreateApprovalRequest,
): Promise<ApprovalRequest> {
  const response = await apiClient.post<ApprovalRequest>(
    `/api/v1/workspaces/${workspaceId}/approvals/requests`,
    request,
    { headers: { Authorization: `Bearer ${token}` } },
  )
  return response.data
}

export async function decideApprovalRequest(
  token: string,
  workspaceId: string,
  requestId: string,
  decision: 'Approved' | 'Rejected',
): Promise<ApprovalRequest> {
  const response = await apiClient.post<ApprovalRequest>(
    `/api/v1/workspaces/${workspaceId}/approvals/requests/${requestId}/decision`,
    { decision },
    { headers: { Authorization: `Bearer ${token}` } },
  )
  return response.data
}

export async function executeApprovalRequest(
  token: string,
  workspaceId: string,
  requestId: string,
): Promise<ApprovalRequest> {
  const response = await apiClient.post<ApprovalRequest>(
    `/api/v1/workspaces/${workspaceId}/approvals/requests/${requestId}/execute`,
    {},
    { headers: { Authorization: `Bearer ${token}` } },
  )
  return response.data
}

export async function listApprovalTools(
  token: string,
  workspaceId: string,
  signal?: AbortSignal,
): Promise<McpTool[]> {
  const response = await apiClient.get<McpTool[]>(
    `/api/v1/mcp/workspaces/${workspaceId}/tools`,
    { headers: { Authorization: `Bearer ${token}` }, signal },
  )
  return response.data
}
