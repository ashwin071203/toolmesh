import { useMutation, useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { exportAuditEvents, listAuditEvents } from '../services/audit'
import type { AuditFilters } from '../services/audit'

interface AuditPanelProps {
  token: string | null
  workspaceId: string | null
}

export function AuditPanel({ token, workspaceId }: AuditPanelProps) {
  const [eventType, setEventType] = useState('')
  const [action, setAction] = useState('')
  const [actorUserId, setActorUserId] = useState('')
  const [fromLocal, setFromLocal] = useState('')
  const [toLocal, setToLocal] = useState('')
  const [page, setPage] = useState(1)
  const pageSize = 25
  const filters: AuditFilters = {
    page,
    pageSize,
    eventType: eventType.trim() || undefined,
    action: action.trim() || undefined,
    actorUserId: actorUserId.trim() || undefined,
    fromUtc: fromLocal ? new Date(fromLocal).toISOString() : undefined,
    toUtc: toLocal ? new Date(toLocal).toISOString() : undefined,
  }
  const history = useQuery({
    queryKey: ['audit', token, workspaceId, filters],
    queryFn: ({ signal }) => listAuditEvents(token ?? '', workspaceId ?? '', filters, signal),
    enabled: Boolean(token && workspaceId),
  })
  const exportCsv = useMutation({
    mutationFn: () => exportAuditEvents(token ?? '', workspaceId ?? '', filters),
    onSuccess: (file) => {
      const url = URL.createObjectURL(file)
      const link = document.createElement('a')
      link.href = url
      link.download = `toolmesh-audit-${workspaceId}.csv`
      link.click()
      window.setTimeout(() => URL.revokeObjectURL(url), 0)
    },
  })

  if (!workspaceId) {
    return <p className="empty-state">Create or select a workspace to inspect its audit history.</p>
  }

  return (
    <section className="integration-list mb-4" aria-labelledby="audit-heading">
      <div className="d-flex flex-wrap align-items-center justify-content-between gap-2 mb-3">
        <div>
          <p className="eyebrow smaller mb-1">Governance</p>
          <h3 id="audit-heading" className="mb-0">Audit history</h3>
        </div>
        <button
          type="button"
          className="btn btn-sm btn-outline-primary"
          disabled={exportCsv.isPending}
          onClick={() => exportCsv.mutate()}
        >
          {exportCsv.isPending ? 'Preparing…' : 'Export CSV'}
        </button>
      </div>
      {exportCsv.isError ? (
        <p className="text-danger" role="alert">Audit export failed: {exportCsv.error.message}</p>
      ) : null}

      <div className="row g-2 mb-3">
        <div className="col-md-4">
          <label className="form-label" htmlFor="audit-event-type">Event type</label>
          <input
            id="audit-event-type"
            className="form-control"
            maxLength={80}
            value={eventType}
            onChange={(event) => {
              setEventType(event.currentTarget.value)
              setPage(1)
            }}
            placeholder="Approval"
          />
        </div>
        <div className="col-md-4">
          <label className="form-label" htmlFor="audit-action">Action</label>
          <input
            id="audit-action"
            className="form-control"
            maxLength={120}
            value={action}
            onChange={(event) => {
              setAction(event.currentTarget.value)
              setPage(1)
            }}
            placeholder="ApprovalRequested"
          />
        </div>
        <div className="col-md-4">
          <label className="form-label" htmlFor="audit-actor-user">Actor user ID</label>
          <input
            id="audit-actor-user"
            className="form-control"
            maxLength={36}
            value={actorUserId}
            onChange={(event) => {
              setActorUserId(event.currentTarget.value)
              setPage(1)
            }}
            placeholder="User ID"
          />
        </div>
        <div className="col-md-4">
          <label className="form-label" htmlFor="audit-from">From</label>
          <input
            id="audit-from"
            type="datetime-local"
            className="form-control"
            value={fromLocal}
            onChange={(event) => {
              setFromLocal(event.currentTarget.value)
              setPage(1)
            }}
          />
        </div>
        <div className="col-md-4">
          <label className="form-label" htmlFor="audit-to">To</label>
          <input
            id="audit-to"
            type="datetime-local"
            className="form-control"
            value={toLocal}
            onChange={(event) => {
              setToLocal(event.currentTarget.value)
              setPage(1)
            }}
          />
        </div>
      </div>

      {history.isError ? <p className="text-danger" role="alert">Audit history could not be loaded: {history.error.message}</p> : null}
      {history.isPending ? <p className="empty-state">Loading audit history…</p> : null}
      {history.data?.items.length === 0 ? <p className="empty-state">No matching audit events.</p> : null}
      {history.data && history.data.items.length > 0 ? (
        <div className="table-responsive">
          <table className="table table-sm align-middle">
            <thead>
              <tr>
                <th scope="col">Time</th>
                <th scope="col">Action</th>
                <th scope="col">Target</th>
                <th scope="col">Outcome</th>
                <th scope="col">Correlation</th>
              </tr>
            </thead>
            <tbody>
              {history.data.items.map((item) => (
                <tr key={item.id}>
                  <td className="text-nowrap">{new Date(item.occurredAtUtc).toLocaleString()}</td>
                  <td>
                    <strong>{item.action}</strong>
                    <div className="small text-secondary">{item.eventType}</div>
                  </td>
                  <td>
                    {item.provider ? `${item.provider} · ` : ''}{item.targetResource ?? item.targetType}
                    {item.toolIdentifier ? <div className="small text-secondary">{item.toolIdentifier}</div> : null}
                  </td>
                  <td>
                    <span className={`badge ${item.outcome === 'Succeeded' ? 'text-bg-success' : 'text-bg-secondary'}`}>
                      {item.outcome}
                    </span>
                    {item.failureClassification ? <div className="small text-danger">{item.failureClassification}</div> : null}
                  </td>
                  <td className="small font-monospace">{item.correlationId}</td>
                </tr>
              ))}
            </tbody>
          </table>
          <div className="d-flex align-items-center justify-content-between">
            <span className="small text-secondary">{history.data.totalCount} events · page {page}</span>
            <div className="d-flex gap-2">
              <button
                type="button"
                className="btn btn-sm btn-outline-secondary"
                disabled={page <= 1 || history.isFetching}
                onClick={() => setPage((current) => current - 1)}
              >
                Previous
              </button>
              <button
                type="button"
                className="btn btn-sm btn-outline-secondary"
                disabled={page * pageSize >= history.data.totalCount || history.isFetching}
                onClick={() => setPage((current) => current + 1)}
              >
                Next
              </button>
            </div>
          </div>
        </div>
      ) : null}
    </section>
  )
}
