import { useQuery } from '@tanstack/react-query'
import { listAgentConversations } from '../../agents/services/agents'
import { listApprovalRequests } from '../../approvals/services/approvals'
import { listAuditEvents } from '../../audit/services/audit'
import { listIntegrationCatalog, listIntegrations } from '../../integrations/services/integrations'
import { listKnowledgeDocuments } from '../../knowledge/services/knowledge'
import { listMcpServers, listMcpTools } from '../../mcp-gateway/services/mcp'

/**
 * Workspace metrics for the overview page. Every number is derived from the
 * corresponding backend list endpoint; nothing is estimated or hard-coded.
 */
export function useDashboardMetrics(
  token: string | null,
  workspaceId: string | null,
  canInspectAudit: boolean,
) {
  const enabled = Boolean(token && workspaceId)
  const t = token ?? ''
  const w = workspaceId ?? ''

  const catalog = useQuery({
    queryKey: ['dashboard', 'integration-catalog', token],
    queryFn: () => listIntegrationCatalog(t),
    enabled: Boolean(token),
    staleTime: 5 * 60_000,
  })
  const integrations = useQuery({
    queryKey: ['dashboard', 'integrations', workspaceId],
    queryFn: () => listIntegrations(t, w),
    enabled,
  })
  const servers = useQuery({
    queryKey: ['dashboard', 'mcp-servers', workspaceId],
    queryFn: () => listMcpServers(t, w),
    enabled,
  })
  const tools = useQuery({
    queryKey: ['dashboard', 'mcp-tools', workspaceId],
    queryFn: () => listMcpTools(t, w),
    enabled,
  })
  const approvals = useQuery({
    queryKey: ['dashboard', 'approvals', workspaceId],
    queryFn: ({ signal }) => listApprovalRequests(t, w, signal),
    enabled,
    refetchInterval: 30_000,
  })
  const documents = useQuery({
    queryKey: ['dashboard', 'documents', workspaceId],
    queryFn: ({ signal }) => listKnowledgeDocuments(t, w, undefined, signal),
    enabled,
  })
  const conversations = useQuery({
    queryKey: ['dashboard', 'conversations', workspaceId],
    queryFn: ({ signal }) => listAgentConversations(t, w, signal),
    enabled,
  })
  const audit = useQuery({
    queryKey: ['dashboard', 'audit', workspaceId],
    queryFn: ({ signal }) => listAuditEvents(t, w, { page: 1, pageSize: 6 }, signal),
    enabled: enabled && canInspectAudit,
  })

  const integrationList = integrations.data ?? []
  const connectedIntegrations = integrationList.filter((item) => item.status === 'Connected')
  const toolList = tools.data ?? []
  const documentList = documents.data ?? []
  const indexedDocuments = documentList.filter((item) => item.status === 'Indexed')
  const failedDocuments = documentList.filter((item) => item.status === 'Failed')
  const serverList = servers.data ?? []

  return {
    catalog: catalog.data ?? [],
    integrations: integrationList,
    connectedIntegrations,
    servers: serverList,
    healthyServers: serverList.filter((item) => item.status === 'Healthy'),
    tools: toolList,
    enabledTools: toolList.filter((item) => item.enabled),
    approvals: approvals.data ?? [],
    pendingApprovals: (approvals.data ?? []).filter((item) => item.status === 'Pending'),
    documents: documentList,
    indexedDocuments,
    failedDocuments,
    conversations: conversations.data ?? [],
    auditEvents: audit.data?.items ?? [],
    auditTotal: audit.data?.totalCount ?? 0,
    loading: {
      integrations: integrations.isPending && enabled,
      servers: servers.isPending && enabled,
      tools: tools.isPending && enabled,
      approvals: approvals.isPending && enabled,
      documents: documents.isPending && enabled,
      conversations: conversations.isPending && enabled,
      audit: audit.isPending && enabled && canInspectAudit,
    },
  }
}
