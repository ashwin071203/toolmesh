import { Activity, CircleAlert, Database, RefreshCw, Server } from 'lucide-react'
import type { ReactNode } from 'react'
import type { HealthCheckStatus, HealthResponse } from '../services/health'

interface HealthPanelProps {
  data: HealthResponse | undefined
  error: Error | null
  isError: boolean
  isFetching: boolean
  isPending: boolean
  onRefresh: () => void
}

export function HealthPanel({
  data,
  error,
  isError,
  isFetching,
  isPending,
  onRefresh,
}: HealthPanelProps) {
  const checks = data?.checks

  return (
    <>
      <div className="section-heading">
        <div>
          <h2>System health</h2>
          <p>Readiness of the platform services ToolMesh depends on.</p>
        </div>
        <button
          className="btn btn-outline-secondary refresh-button"
          type="button"
          onClick={onRefresh}
          disabled={isFetching}
        >
          <RefreshCw aria-hidden="true" size={16} className={isFetching ? 'spin' : undefined} />
          Refresh status
        </button>
      </div>

      <section className={`status-banner ${isError ? 'status-banner-error' : ''}`} aria-live="polite">
        <div className="status-icon">
          {isError ? <CircleAlert aria-hidden="true" size={20} /> : <Activity aria-hidden="true" size={20} />}
        </div>
        <div className="status-copy">
          <strong>
            {isPending
              ? 'Checking platform readiness'
              : isError
                ? 'Platform services need attention'
                : `Platform ${data!.status.toLowerCase()}`}
          </strong>
          <span>
            {isError ? error!.message : 'Status is read directly from the ToolMesh API.'}
          </span>
        </div>
      </section>

      <div className="section-heading">
        <div>
          <h2>Core services</h2>
          <p>Live dependency checks reported by the backend.</p>
        </div>
        <span className="updated-label">
          {isFetching ? 'Updating' : 'Auto-updates every 15 seconds'}
        </span>
      </div>

      <div className="row g-3">
        <ServiceCard
          name="PostgreSQL"
          icon={<Database aria-hidden="true" size={19} />}
          check={checks?.postgresql}
          isLoading={isPending}
        />
        <ServiceCard
          name="Redis"
          icon={<Server aria-hidden="true" size={19} />}
          check={checks?.redis}
          isLoading={isPending}
        />
      </div>
    </>
  )
}

interface ServiceCardProps {
  name: string
  icon: ReactNode
  check: HealthCheckStatus | undefined
  isLoading: boolean
}

function ServiceCard({ name, icon, check, isLoading }: ServiceCardProps) {
  const statusLabel = isLoading ? 'Checking' : check?.status ?? 'Unavailable'
  const statusClass =
    check?.status === 'Healthy'
      ? 'service-status-healthy'
      : check?.status === 'Unhealthy'
        ? 'service-status-unhealthy'
        : 'service-status-unknown'

  return (
    <div className="col-12 col-md-6">
      <article className="card service-card h-100">
        <div className="service-card-top">
          <div className="service-icon">{icon}</div>
          <span className={`service-status ${statusClass}`}>
            <span aria-hidden="true" className="status-dot" />
            {statusLabel}
          </span>
        </div>
        <h3>{name}</h3>
        <p>
          {isLoading
            ? 'Waiting for the backend health check.'
            : check?.description ?? 'No readiness result received from the API.'}
        </p>
      </article>
    </div>
  )
}
