import { apiClient } from '../../../shared/apiClient'
import type { AuditEventPage } from '../../../shared/types'

export type AuditFilters = {
  page: number
  pageSize: number
  eventType?: string
  action?: string
  actorUserId?: string
  fromUtc?: string
  toUtc?: string
}

export async function listAuditEvents(
  token: string,
  workspaceId: string,
  filters: AuditFilters,
  signal?: AbortSignal,
): Promise<AuditEventPage> {
  const response = await apiClient.get<AuditEventPage>(
    `/api/v1/workspaces/${workspaceId}/audit`,
    { headers: { Authorization: `Bearer ${token}` }, params: filters, signal },
  )
  return response.data
}

export async function exportAuditEvents(
  token: string,
  workspaceId: string,
  filters: AuditFilters,
): Promise<Blob> {
  const response = await apiClient.get<Blob>(
    `/api/v1/workspaces/${workspaceId}/audit/export`,
    { headers: { Authorization: `Bearer ${token}` }, params: filters, responseType: 'blob' },
  )
  return response.data
}
