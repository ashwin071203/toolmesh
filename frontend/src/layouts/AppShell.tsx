import {
  Bot,
  BookOpen,
  Building2,
  CircleUser,
  LayoutDashboard,
  LogOut,
  Menu,
  Plug,
  ScrollText,
  ShieldCheck,
  Waypoints,
  X,
} from 'lucide-react'
import { useState } from 'react'
import type { ReactNode } from 'react'
import { NavLink, useLocation } from 'react-router-dom'
import { BrandMark } from '../components/BrandMark'
import type { UserProfile, WorkspaceSummary } from '../shared/types'

type NavItem = { path: string; label: string; icon: ReactNode; auditOnly?: boolean; badge?: number }

interface AppShellProps {
  children: ReactNode
  user: UserProfile | null
  workspaces: WorkspaceSummary[] | undefined
  activeWorkspaceId: string | null
  onSelectWorkspace: (workspaceId: string) => void
  onLogout: () => void
  canInspectAudit: boolean
  pendingApprovals: number
  platformHealthy: boolean | null
}

export function AppShell({
  children,
  user,
  workspaces,
  activeWorkspaceId,
  onSelectWorkspace,
  onLogout,
  canInspectAudit,
  pendingApprovals,
  platformHealthy,
}: AppShellProps) {
  const [navOpen, setNavOpen] = useState(false)
  const location = useLocation()

  const groups: { label: string; items: NavItem[] }[] = [
    {
      label: 'Workspace',
      items: [{ path: '/', label: 'Overview', icon: <LayoutDashboard size={18} /> }],
    },
    {
      label: 'Connect',
      items: [
        { path: '/integrations', label: 'Integrations', icon: <Plug size={18} /> },
        { path: '/mcp', label: 'MCP gateway', icon: <Waypoints size={18} /> },
      ],
    },
    {
      label: 'Intelligence',
      items: [
        { path: '/knowledge', label: 'Knowledge', icon: <BookOpen size={18} /> },
        { path: '/agents', label: 'AI agents', icon: <Bot size={18} /> },
      ],
    },
    {
      label: 'Governance',
      items: [
        { path: '/approvals', label: 'Approvals', icon: <ShieldCheck size={18} />, badge: pendingApprovals },
        { path: '/audit', label: 'Audit log', icon: <ScrollText size={18} />, auditOnly: true },
      ],
    },
    {
      label: 'Administration',
      items: [
        { path: '/workspaces', label: 'Workspaces', icon: <Building2 size={18} /> },
        { path: '/account', label: 'Account', icon: <CircleUser size={18} /> },
      ],
    },
  ]

  const current = groups
    .flatMap((group) => group.items)
    .find((item) => (item.path === '/' ? location.pathname === '/' : location.pathname.startsWith(item.path)))
  const activeWorkspace = workspaces?.find((item) => item.id === activeWorkspaceId)
  const initials = `${user?.firstName?.charAt(0) ?? ''}${user?.lastName?.charAt(0) ?? ''}`.toUpperCase() || 'TM'

  return (
    <div className={`app-shell${navOpen ? ' nav-open' : ''}`}>
      <div className="sidebar-backdrop" onClick={() => setNavOpen(false)} aria-hidden="true" />
      <nav className="app-sidebar" aria-label="Primary navigation">
        <div className="d-flex align-items-start justify-content-between">
          <BrandMark subtitle="AI integration platform" />
          <button
            type="button"
            className="icon-button menu-toggle"
            onClick={() => setNavOpen(false)}
            aria-label="Close navigation"
          >
            <X size={18} />
          </button>
        </div>
        {groups.map((group) => {
          const items = group.items.filter((item) => !item.auditOnly || canInspectAudit)
          if (items.length === 0) return null
          return (
            <div className="nav-group" key={group.label}>
              <p className="nav-group-label">{group.label}</p>
              {items.map((item) => (
                <NavLink
                  key={item.path}
                  className={({ isActive }) => `app-nav-link${isActive ? ' active' : ''}`}
                  to={item.path}
                  end={item.path === '/'}
                  onClick={() => setNavOpen(false)}
                >
                  <span aria-hidden="true">{item.icon}</span>
                  {item.label}
                  {item.badge ? (
                    <span className="nav-count" aria-label={`${item.badge} pending`}>
                      {item.badge}
                    </span>
                  ) : null}
                </NavLink>
              ))}
            </div>
          )
        })}
        <div className="sidebar-footer">
          <span className={`health-pill ${platformHealthy === null ? '' : platformHealthy ? 'ok' : 'bad'}`}>
            <span className="dot" aria-hidden="true" />
            {platformHealthy === null
              ? 'Checking platform…'
              : platformHealthy
                ? 'All systems operational'
                : 'Platform degraded'}
          </span>
        </div>
      </nav>

      <div className="app-main">
        <header className="topbar">
          <button
            type="button"
            className="icon-button menu-toggle"
            onClick={() => setNavOpen(true)}
            aria-label="Open navigation"
          >
            <Menu size={20} />
          </button>
          <div className="topbar-title">
            {activeWorkspace ? `${activeWorkspace.name} / ` : ''}
            <strong>{current?.label ?? 'ToolMesh'}</strong>
          </div>
          <div className="topbar-actions">
            {workspaces && workspaces.length > 0 ? (
              <div className="workspace-switcher">
                <Building2 size={15} aria-hidden="true" />
                <label className="visually-hidden" htmlFor="active-workspace">
                  Active workspace
                </label>
                <select
                  id="active-workspace"
                  className="form-select form-select-sm"
                  value={activeWorkspaceId ?? ''}
                  onChange={(event) => onSelectWorkspace(event.target.value)}
                >
                  {workspaces.map((item) => (
                    <option key={item.id} value={item.id}>
                      {item.name}
                    </option>
                  ))}
                </select>
              </div>
            ) : null}
            <div className="user-chip">
              <NavLink to="/account" className="avatar text-decoration-none" aria-label="Account settings">
                {initials}
              </NavLink>
              <span className="user-chip-name">
                {user ? `${user.firstName} ${user.lastName}` : 'Account'}
              </span>
              <button type="button" className="icon-button" onClick={onLogout} aria-label="Sign out" title="Sign out">
                <LogOut size={16} />
              </button>
            </div>
          </div>
        </header>
        <main className="app-content">{children}</main>
      </div>
    </div>
  )
}
