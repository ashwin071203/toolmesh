export interface HealthCheckStatus {
  status: string
  description: string | null
}

export interface HealthResponse {
  status: string
  checks: Record<string, HealthCheckStatus>
}

const apiBaseUrl = import.meta.env.VITE_API_BASE_URL ?? '/api/v1'

export async function fetchReadiness(
  signal?: AbortSignal,
): Promise<HealthResponse> {
  const response = await fetch(`${apiBaseUrl}/health/ready`, {
    headers: { Accept: 'application/json' },
    signal,
  })

  const payload = (await response.json()) as HealthResponse
  if (!response.ok) {
    throw new Error(
      `Backend readiness check failed (${response.status}): ${payload.status}`,
    )
  }

  return payload
}
