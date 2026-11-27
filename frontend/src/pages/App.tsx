import { useQuery } from '@tanstack/react-query'
import { ShieldCheck } from 'lucide-react'
import { Navigate, Route, Routes } from 'react-router-dom'
import { AgentPanel } from '../features/agents/components/AgentPanel'
import { listApprovalRequests } from '../features/approvals/services/approvals'
import { ApprovalPanel } from '../features/approvals/components/ApprovalPanel'
import { AuditPanel } from '../features/audit/components/AuditPanel'
import { IdentityPanel } from '../features/auth/components/IdentityPanel'
import { useAuthentication } from '../features/auth/hooks/useAuthentication'
import { DashboardPage } from '../features/dashboard/components/DashboardPage'
import { fetchReadiness } from '../features/health/services/health'
import { IntegrationsPanel } from '../features/integrations/components/IntegrationsPanel'
import { useIntegrationDashboard } from '../features/integrations/hooks/useIntegrationDashboard'
import { KnowledgePanel } from '../features/knowledge/components/KnowledgePanel'
import { McpGatewayPanel } from '../features/mcp-gateway/components/McpGatewayPanel'
import { useMcpDashboard } from '../features/mcp-gateway/hooks/useMcpDashboard'
import { TeamPanel } from '../features/workspaces/components/TeamPanel'
import { WorkspacePanel } from '../features/workspaces/components/WorkspacePanel'
import { useWorkspaceDashboard } from '../features/workspaces/hooks/useWorkspaceDashboard'
import { AppShell } from '../layouts/AppShell'
import { AuthLanding } from './AuthLanding'
import '../styles/page.css'

function App() {
  const readiness = useQuery({
    queryKey: ['health', 'ready'],
    queryFn: ({ signal }) => fetchReadiness(signal),
    refetchInterval: 15_000,
    retry: 1,
  })

  const auth = useAuthentication()
  const workspace = useWorkspaceDashboard(auth.token)
  const workspaceId = workspace.activeWorkspaceId
  const activeWorkspace = workspace.workspaces?.find((item) => item.id === workspaceId)
  const selectedWorkspaceRole = activeWorkspace?.userRole
  const canManageWorkspace = ['Owner', 'Administrator'].includes(selectedWorkspaceRole ?? '')
  const canInspectAudit = ['Owner', 'Administrator', 'Auditor'].includes(selectedWorkspaceRole ?? '')
  const mcp = useMcpDashboard(auth.token, workspaceId, canManageWorkspace)
  const integrations = useIntegrationDashboard(auth.token, workspaceId)
  // Shares its cache entry with the dashboard metrics so the sidebar badge stays in sync.
  const approvals = useQuery({
    queryKey: ['dashboard', 'approvals', workspaceId],
    queryFn: ({ signal }) => listApprovalRequests(auth.token ?? '', workspaceId ?? '', signal),
    enabled: Boolean(auth.token && workspaceId),
    refetchInterval: 30_000,
  })
  const pendingApprovals = (approvals.data ?? []).filter((item) => item.status === 'Pending').length

  const identityPanel = (
    <IdentityPanel
      authMode={auth.authMode}
      onAuthModeChange={auth.setAuthMode}
      onLogin={auth.handleLogin}
      onRegister={auth.handleRegister}
      onRequestPasswordReset={auth.handleRequestPasswordReset}
      onResetPassword={auth.handleResetPassword}
      onRequestEmailVerification={auth.handleSendEmailVerification}
      onUpdateProfile={auth.handleUpdateProfile}
      profile={auth.profile}
      resetToken={auth.resetToken}
      message={auth.message}
      error={auth.error}
      signedIn={Boolean(auth.token)}
      user={auth.user}
    />
  )

  if (!auth.token) {
    return <AuthLanding>{identityPanel}</AuthLanding>
  }

  return (
    <AppShell
      user={auth.user}
      workspaces={workspace.workspaces}
      activeWorkspaceId={workspaceId}
      onSelectWorkspace={workspace.selectWorkspace}
      onLogout={() => void auth.handleLogout()}
      canInspectAudit={canInspectAudit}
      pendingApprovals={pendingApprovals}
      platformHealthy={readiness.isPending ? null : readiness.data?.status === 'Healthy'}
    >
      <Routes>
        <Route
          path="/"
          element={(
            <DashboardPage
              token={auth.token}
              workspaceId={workspaceId}
              workspaceName={activeWorkspace?.name ?? null}
              firstName={auth.user?.firstName ?? null}
              canInspectAudit={canInspectAudit}
              readiness={{
                data: readiness.data,
                error: readiness.error,
                isError: readiness.isError,
                isFetching: readiness.isFetching,
                isPending: readiness.isPending,
                refetch: () => void readiness.refetch(),
              }}
            />
          )}
        />
        <Route
          path="/integrations"
          element={(
            <section>
              <PageHeading
                eyebrow="Connect"
                title="Integration hub"
                description="Connect business applications over OAuth. Credentials are encrypted and never sent to the browser."
              />
              <IntegrationsPanel
                catalog={integrations.catalog}
                catalogError={integrations.catalogError}
                integrations={integrations.integrations}
                isLoading={integrations.isLoading}
                isConnecting={integrations.connectingProvider}
                connectionError={integrations.connectError}
                actionError={integrations.actionError}
                canManage={canManageWorkspace}
                onConnect={integrations.connect}
                onDisconnect={integrations.disconnect}
                onRefresh={integrations.refresh}
                workspaceAvailable={Boolean(workspaceId)}
              />
            </section>
          )}
        />
        <Route
          path="/mcp"
          element={(
            <section>
              <PageHeading
                eyebrow="Connect"
                title="MCP gateway"
                description="Register MCP servers and clients, discover tools, set risk policy and test invocations."
              />
              <McpGatewayPanel
                canManage={canManageWorkspace}
                clients={mcp.clients}
                discoveryHistory={mcp.discoveryHistory}
                onDiscoverServer={mcp.discoverServer}
                onDisconnectServer={mcp.disconnectServer}
                invocationHistory={mcp.invocationHistory}
                onInvokeTool={mcp.invokeTool}
                onRegisterClient={mcp.registerClient}
                onRegisterServer={mcp.registerServer}
                onRevokeClient={mcp.revokeClient}
                onRotateClientCredential={mcp.rotateClientCredential}
                onUpdateToolPolicy={mcp.updateToolPolicy}
                servers={mcp.servers}
                tools={mcp.tools}
                workspaceAvailable={Boolean(workspaceId)}
                workspaceId={workspaceId}
              />
            </section>
          )}
        />
        <Route
          path="/knowledge"
          element={(
            <section>
              <PageHeading
                eyebrow="Intelligence"
                title="Knowledge base"
                description="Upload documents, sync connected sources, and ask questions that come back with verifiable citations."
              />
              <KnowledgePanel token={auth.token} workspaceId={workspaceId} />
            </section>
          )}
        />
        <Route
          path="/agents"
          element={(
            <section>
              <PageHeading
                eyebrow="Intelligence"
                title="AI agents"
                description="Configure bounded agent profiles, chat, and inspect every plan step and tool call."
              />
              <AgentPanel token={auth.token} workspaceId={workspaceId} canManage={canManageWorkspace} />
            </section>
          )}
        />
        <Route
          path="/approvals"
          element={(
            <section>
              <PageHeading
                eyebrow="Governance"
                title="Approval center"
                description="Sensitive operations wait here for a human decision bound to the exact parameters reviewed."
              />
              <ApprovalPanel
                token={auth.token}
                workspaceId={workspaceId}
                userId={auth.user?.id ?? null}
                canManage={canManageWorkspace}
                memberNames={Object.fromEntries(
                  (workspace.workspaceDetail?.members ?? []).map((member) => [
                    member.userId,
                    `${member.firstName} ${member.lastName}`,
                  ]),
                )}
              />
            </section>
          )}
        />
        <Route
          path="/audit"
          element={canInspectAudit ? (
            <section>
              <PageHeading
                eyebrow="Governance"
                title="Audit log"
                description="Append-only history of business operations, policy decisions and outcomes."
              />
              <AuditPanel token={auth.token} workspaceId={workspaceId} />
            </section>
          ) : <AccessDenied />}
        />
        <Route
          path="/workspaces"
          element={(
            <section>
              <PageHeading
                eyebrow="Administration"
                title="Workspaces"
                description="Create workspaces, manage members and roles, and respond to invitations."
              />
              <WorkspacePanel
                invitations={workspace.invitations}
                isLoading={workspace.isLoading}
                onCreate={workspace.createWorkspace}
                onUpdateWorkspace={workspace.updateWorkspace}
                onTransferOwnership={workspace.transferOwnership}
                onSelectWorkspace={workspace.selectWorkspace}
                onRespondToInvitation={workspace.respondToInvitation}
                activeWorkspaceId={workspaceId}
                workspaceDetail={workspace.workspaceDetail}
                workspaceError={workspace.workspaceError}
                signedIn
                workspaces={workspace.workspaces}
              >
                {null}
              </WorkspacePanel>
              {workspace.workspaceDetail ? (
                <TeamPanel
                  key={workspace.workspaceDetail.id}
                  token={auth.token}
                  workspace={workspace.workspaceDetail}
                  currentUserId={auth.user?.id ?? null}
                />
              ) : null}
            </section>
          )}
        />
        <Route
          path="/account"
          element={(
            <section>
              <PageHeading
                eyebrow="Administration"
                title="Account"
                description="Manage your profile and email verification."
              />
              {identityPanel}
            </section>
          )}
        />
        <Route path="*" element={<Navigate to="/" replace />} />
      </Routes>
    </AppShell>
  )
}

function PageHeading({ eyebrow, title, description }: { eyebrow: string; title: string; description: string }) {
  return (
    <header className="page-heading">
      <div>
        <p className="eyebrow">{eyebrow}</p>
        <h1>{title}</h1>
        <p className="lead-copy">{description}</p>
      </div>
    </header>
  )
}

function AccessDenied() {
  return (
    <section className="access-denied" role="status">
      <div className="panel-header">
        <div className="panel-icon">
          <ShieldCheck aria-hidden="true" size={18} />
        </div>
        <h1 className="mb-0">Audit access restricted</h1>
      </div>
      <p className="empty-state">Only workspace owners, administrators, and auditors can view audit history.</p>
    </section>
  )
}

export default App
