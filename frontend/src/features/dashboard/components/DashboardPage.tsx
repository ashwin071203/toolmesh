import {
  ArrowRight,
  ArrowUpRight,
  BookOpen,
  Bot,
  CircleAlert,
  CircleCheck,
  Clock,
  FileText,
  MessageSquare,
  Plug,
  ShieldCheck,
  Sparkles,
  Waypoints,
  Wrench,
} from 'lucide-react'
import type { ReactNode } from 'react'
import { Link } from 'react-router-dom'
import bannerArt from '../../../assets/banner-orbit.svg'
import type { HealthResponse } from '../../health/services/health'
import { HealthPanel } from '../../health/components/HealthPanel'
import { useDashboardMetrics } from '../hooks/useDashboardMetrics'

interface DashboardPageProps {
  token: string | null
  workspaceId: string | null
  workspaceName: string | null
  firstName: string | null
  canInspectAudit: boolean
  readiness: {
    data: HealthResponse | undefined
    error: Error | null
    isError: boolean
    isFetching: boolean
    isPending: boolean
    refetch: () => void
  }
}

export function DashboardPage({
  token,
  workspaceId,
  workspaceName,
  firstName,
  canInspectAudit,
  readiness,
}: DashboardPageProps) {
  const metrics = useDashboardMetrics(token, workspaceId, canInspectAudit)
  const connectedProviders = new Set(metrics.connectedIntegrations.map((item) => item.provider))
  const indexedShare = metrics.documents.length
    ? Math.round((metrics.indexedDocuments.length / metrics.documents.length) * 100)
    : 0

  return (
    <section>
      <div className="hero-banner">
        <div>
          <p className="eyebrow">{workspaceName ?? 'ToolMesh'}</p>
          <h1>
            {greeting()}, <span>{firstName ?? 'there'}</span>.
          </h1>
          <p>
            One connection, every business tool, any AI assistant. Here is what is live in your
            workspace right now.
          </p>
          <div className="hero-actions">
            <Link className="btn btn-primary" to="/agents">
              <Sparkles size={16} aria-hidden="true" /> Ask an agent
            </Link>
            <Link className="btn btn-outline-primary" to="/knowledge">
              <BookOpen size={16} aria-hidden="true" /> Add knowledge
            </Link>
          </div>
        </div>
        <img src={bannerArt} alt="" />
      </div>

      {!workspaceId ? (
        <div className="workspace-cta mb-4">
          <p>
            You are not a member of any workspace yet. <Link to="/workspaces">Create a workspace</Link> to
            connect tools, upload knowledge and run agents.
          </p>
        </div>
      ) : null}

      <div className="stat-grid" aria-label="Workspace metrics">
        <StatCard
          to="/approvals"
          accent={metrics.pendingApprovals.length > 0}
          icon={<ShieldCheck size={18} />}
          value={metrics.pendingApprovals.length}
          label="Pending approvals"
          sub={`${metrics.approvals.length} total requests`}
          loading={metrics.loading.approvals}
        />
        <StatCard
          to="/integrations"
          icon={<Plug size={18} />}
          value={metrics.connectedIntegrations.length}
          label="Connected apps"
          sub={`of ${metrics.catalog.length || 5} supported providers`}
          loading={metrics.loading.integrations}
        />
        <StatCard
          to="/mcp"
          icon={<Waypoints size={18} />}
          value={metrics.servers.length}
          label="MCP servers"
          sub={`${metrics.healthyServers.length} healthy`}
          loading={metrics.loading.servers}
        />
        <StatCard
          to="/mcp"
          icon={<Wrench size={18} />}
          value={metrics.enabledTools.length}
          label="Tools enabled"
          sub={`${metrics.tools.length} discovered`}
          loading={metrics.loading.tools}
        />
        <StatCard
          to="/knowledge"
          icon={<FileText size={18} />}
          value={metrics.indexedDocuments.length}
          label="Indexed documents"
          sub={
            metrics.failedDocuments.length
              ? `${metrics.failedDocuments.length} failed processing`
              : `${metrics.documents.length} uploaded`
          }
          loading={metrics.loading.documents}
        />
        <StatCard
          to="/agents"
          icon={<MessageSquare size={18} />}
          value={metrics.conversations.length}
          label="Conversations"
          sub={`${metrics.conversations.filter((item) => item.activeExecutionId).length} running now`}
          loading={metrics.loading.conversations}
        />
      </div>

      <div className="dash-grid">
        <div className="dash-card">
          <div className="dash-card-header">
            <h2>{canInspectAudit ? 'Recent activity' : 'Recent documents'}</h2>
            <Link to={canInspectAudit ? '/audit' : '/knowledge'}>
              View all <ArrowRight size={14} aria-hidden="true" />
            </Link>
          </div>
          {canInspectAudit ? (
            <ActivityFeed events={metrics.auditEvents} loading={metrics.loading.audit} />
          ) : (
            <DocumentFeed documents={metrics.documents.slice(0, 6)} loading={metrics.loading.documents} />
          )}
        </div>

        <div className="dash-card">
          <div className="dash-card-header">
            <h2>Integration hub</h2>
            <Link to="/integrations">
              Manage <ArrowRight size={14} aria-hidden="true" />
            </Link>
          </div>
          <div className="provider-grid mb-3">
            {metrics.catalog.map((provider) => {
              const connected = connectedProviders.has(provider.provider)
              return (
                <div key={provider.provider} className={`provider-tile${connected ? ' connected' : ''}`}>
                  <span className="provider-logo" aria-hidden="true">
                    {provider.displayName.charAt(0)}
                  </span>
                  <span>
                    <span className="provider-name d-block">{provider.displayName}</span>
                    <span className="provider-state">
                      {connected ? 'Connected' : provider.isConfigured ? 'Ready to connect' : 'Needs OAuth app'}
                    </span>
                  </span>
                </div>
              )
            })}
            {metrics.catalog.length === 0 ? <p className="empty-state">Loading providers…</p> : null}
          </div>
          <div className="d-flex justify-content-between small mb-1">
            <span className="text-secondary">Knowledge indexed</span>
            <span className="fw-semibold">{indexedShare}%</span>
          </div>
          <div className="meter" role="progressbar" aria-valuenow={indexedShare} aria-valuemin={0} aria-valuemax={100}>
            <span style={{ width: `${indexedShare}%` }} />
          </div>
        </div>
      </div>

      <div className="section-heading">
        <div>
          <h2>Jump back in</h2>
          <p>Shortcuts to the core ToolMesh workflows.</p>
        </div>
      </div>
      <div className="quick-actions mb-4">
        <QuickAction to="/agents" icon={<Bot size={18} />} title="Run an agent" text="Plan, retrieve and act with guardrails" />
        <QuickAction to="/knowledge" icon={<BookOpen size={18} />} title="Search knowledge" text="Cited answers from your documents" />
        <QuickAction to="/mcp" icon={<Waypoints size={18} />} title="MCP gateway" text="Servers, clients and tool explorer" />
        <QuickAction to="/approvals" icon={<ShieldCheck size={18} />} title="Approval center" text="Review sensitive operations" />
      </div>

      <HealthPanel
        data={readiness.data}
        error={readiness.error}
        isError={readiness.isError}
        isFetching={readiness.isFetching}
        isPending={readiness.isPending}
        onRefresh={readiness.refetch}
      />
    </section>
  )
}

function StatCard({
  to,
  icon,
  value,
  label,
  sub,
  loading,
  accent = false,
}: {
  to: string
  icon: ReactNode
  value: number
  label: string
  sub: string
  loading: boolean
  accent?: boolean
}) {
  return (
    <Link to={to} className={`stat-card${accent ? ' accent' : ''}`}>
      <div className="stat-top">
        <span className="stat-icon" aria-hidden="true">{icon}</span>
        <ArrowUpRight className="stat-arrow" size={16} aria-hidden="true" />
      </div>
      <div className="stat-value">{loading ? <span className="skeleton" aria-label="Loading" /> : value}</div>
      <div className="stat-label">{label}</div>
      <div className="stat-sub">{sub}</div>
    </Link>
  )
}

function QuickAction({ to, icon, title, text }: { to: string; icon: ReactNode; title: string; text: string }) {
  return (
    <Link to={to} className="quick-action">
      <span className="stat-icon" aria-hidden="true">{icon}</span>
      <span>
        <strong>{title}</strong>
        <span>{text}</span>
      </span>
    </Link>
  )
}

function ActivityFeed({
  events,
  loading,
}: {
  events: ReturnType<typeof useDashboardMetrics>['auditEvents']
  loading: boolean
}) {
  if (loading) {
    return <p className="empty-state">Loading activity…</p>
  }
  if (events.length === 0) {
    return <p className="empty-state">No audited operations yet. Activity appears here as your team works.</p>
  }

  return (
    <ul className="feed">
      {events.map((event) => {
        const ok = /succeed|success|approved|completed/i.test(event.outcome)
        const bad = /fail|denied|rejected|error/i.test(event.outcome)
        return (
          <li key={event.id}>
            <span className={`feed-icon ${ok ? 'ok' : bad ? 'bad' : 'warn'}`} aria-hidden="true">
              {ok ? <CircleCheck size={16} /> : bad ? <CircleAlert size={16} /> : <Clock size={16} />}
            </span>
            <span className="feed-body">
              <span className="feed-title d-block">{humanize(event.action)}</span>
              <span className="feed-meta">
                {humanize(event.eventType)}
                {event.provider ? ` · ${event.provider}` : ''} · {event.outcome}
              </span>
            </span>
            <span className="feed-time">{relativeTime(event.occurredAtUtc)}</span>
          </li>
        )
      })}
    </ul>
  )
}

function DocumentFeed({
  documents,
  loading,
}: {
  documents: ReturnType<typeof useDashboardMetrics>['documents']
  loading: boolean
}) {
  if (loading) {
    return <p className="empty-state">Loading documents…</p>
  }
  if (documents.length === 0) {
    return <p className="empty-state">No documents yet. Upload PDF, DOCX, Markdown or text files in Knowledge.</p>
  }

  return (
    <ul className="feed">
      {documents.map((document) => (
        <li key={document.id}>
          <span
            className={`feed-icon ${document.status === 'Indexed' ? 'ok' : document.status === 'Failed' ? 'bad' : 'warn'}`}
            aria-hidden="true"
          >
            <FileText size={16} />
          </span>
          <span className="feed-body">
            <span className="feed-title d-block">{document.name}</span>
            <span className="feed-meta">
              {document.category} · {document.status}
            </span>
          </span>
          <span className="feed-time">{relativeTime(document.createdAt)}</span>
        </li>
      ))}
    </ul>
  )
}

function greeting() {
  const hour = new Date().getHours()
  return hour < 12 ? 'Good morning' : hour < 18 ? 'Good afternoon' : 'Good evening'
}

function humanize(value: string) {
  return value
    .replace(/[._-]+/g, ' ')
    .replace(/([a-z])([A-Z])/g, '$1 $2')
    .replace(/^\w/, (char) => char.toUpperCase())
}

export function relativeTime(iso: string) {
  const seconds = Math.round((Date.now() - new Date(iso).getTime()) / 1000)
  if (Number.isNaN(seconds)) return ''
  if (seconds < 60) return 'just now'
  const minutes = Math.round(seconds / 60)
  if (minutes < 60) return `${minutes}m ago`
  const hours = Math.round(minutes / 60)
  if (hours < 24) return `${hours}h ago`
  return `${Math.round(hours / 24)}d ago`
}
