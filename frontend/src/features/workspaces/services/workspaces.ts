import type { WorkspaceDetail, WorkspaceInvitation, WorkspaceSummary } from '../../../shared/types'
import { apiClient } from '../../../shared/apiClient'

export async function listWorkspaces(token: string): Promise<WorkspaceSummary[]> {
  const { data } = await apiClient.get<WorkspaceSummary[]>('/api/v1/workspaces', {
    headers: {
      Authorization: `Bearer ${token}`,
    },
  })
  return data
}

export async function listPendingInvitations(token: string): Promise<WorkspaceInvitation[]> {
  const { data } = await apiClient.get<WorkspaceInvitation[]>('/api/v1/invitations', {
    headers: {
      Authorization: `Bearer ${token}`,
    },
  })
  return data
}

export async function acceptInvitation(token: string, invitationId: string): Promise<void> {
  await apiClient.post(`/api/v1/invitations/${invitationId}/accept`, null, {
    headers: {
      Authorization: `Bearer ${token}`,
    },
  })
}

export async function rejectInvitation(token: string, invitationId: string): Promise<void> {
  await apiClient.post(`/api/v1/invitations/${invitationId}/reject`, null, {
    headers: {
      Authorization: `Bearer ${token}`,
    },
  })
}

export async function createWorkspace(
  token: string,
  input: { name: string; description?: string },
): Promise<WorkspaceSummary> {
  const { data } = await apiClient.post<WorkspaceSummary>('/api/v1/workspaces', input, {
    headers: {
      Authorization: `Bearer ${token}`,
    },
  })
  return data
}

export async function getWorkspace(token: string, workspaceId: string): Promise<WorkspaceDetail> {
  const { data } = await apiClient.get<WorkspaceDetail>(`/api/v1/workspaces/${workspaceId}`, {
    headers: { Authorization: `Bearer ${token}` },
  })
  return data
}

export async function updateWorkspace(
  token: string,
  workspaceId: string,
  input: { name: string; description?: string },
): Promise<WorkspaceSummary> {
  const { data } = await apiClient.put<WorkspaceSummary>(`/api/v1/workspaces/${workspaceId}`, input, {
    headers: { Authorization: `Bearer ${token}` },
  })
  return data
}

export async function transferWorkspaceOwnership(
  token: string,
  workspaceId: string,
  newOwnerUserId: string,
): Promise<WorkspaceSummary> {
  const { data } = await apiClient.post<WorkspaceSummary>(
    `/api/v1/workspaces/${workspaceId}/ownership`,
    { newOwnerUserId },
    { headers: { Authorization: `Bearer ${token}` } },
  )
  return data
}

export const workspaceRoles = ['Administrator', 'Developer', 'Member', 'Viewer', 'Auditor'] as const
export type AssignableWorkspaceRole = (typeof workspaceRoles)[number]

export async function inviteWorkspaceMember(
  token: string,
  workspaceId: string,
  input: { email: string; role: AssignableWorkspaceRole },
): Promise<WorkspaceInvitation> {
  const { data } = await apiClient.post<WorkspaceInvitation>(
    `/api/v1/workspaces/${workspaceId}/invitations`,
    input,
    { headers: { Authorization: `Bearer ${token}` } },
  )
  return data
}

export async function updateWorkspaceMemberRole(
  token: string,
  workspaceId: string,
  memberUserId: string,
  role: AssignableWorkspaceRole,
): Promise<void> {
  await apiClient.put(
    `/api/v1/workspaces/${workspaceId}/members/${memberUserId}/role`,
    { role },
    { headers: { Authorization: `Bearer ${token}` } },
  )
}

export async function removeWorkspaceMember(token: string, workspaceId: string, memberUserId: string): Promise<void> {
  await apiClient.delete(`/api/v1/workspaces/${workspaceId}/members/${memberUserId}`, {
    headers: { Authorization: `Bearer ${token}` },
  })
}
