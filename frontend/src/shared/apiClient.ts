import axios from 'axios'
import type { InternalAxiosRequestConfig } from 'axios'
import { useAuthStore } from '../features/auth/authStore'
import { getErrorMessage } from './apiError'

export const apiClient = axios.create({
  baseURL: import.meta.env.VITE_API_URL ?? '',
  withCredentials: true,
  headers: {
    'Content-Type': 'application/json',
  },
})

apiClient.interceptors.request.use((config) => {
  const token = useAuthStore.getState().token
  if (token && !config.headers.Authorization) {
    config.headers.Authorization = `Bearer ${token}`
  }
  return config
})

type RetriableRequestConfig = InternalAxiosRequestConfig & { _toolMeshRetried?: boolean }

let refreshRequest: Promise<string> | null = null

const statusMessages: Record<number, string> = {
  400: 'The request was not valid. Check the fields and try again.',
  401: 'Your session has expired. Please sign in again.',
  403: 'You do not have permission to do that in this workspace.',
  404: 'That item no longer exists.',
  409: 'That change conflicts with the current state. Refresh and try again.',
  413: 'The file is too large.',
  415: 'That file type is not supported.',
  503: 'A required service is temporarily unavailable. Try again shortly.',
}

/**
 * Replaces axios's generic "Request failed with status code N" with the server's
 * ProblemDetails text (or a plain-language fallback) so every panel that shows
 * `error.message` displays something a user can act on.
 */
function withReadableMessage(error: unknown): unknown {
  if (axios.isAxiosError(error)) {
    const status = error.response?.status ?? 0
    error.message = getErrorMessage(error, statusMessages[status] ?? error.message)
  }
  return error
}

apiClient.interceptors.response.use(
  (response) => response,
  async (error: unknown) => {
    if (!axios.isAxiosError(error) || error.response?.status !== 401) {
      return Promise.reject(withReadableMessage(error))
    }

    const request = error.config as RetriableRequestConfig | undefined
    const url = request?.url ?? ''
    const authEndpoint =
      url.includes('/api/v1/auth/login') ||
      url.includes('/api/v1/auth/register') ||
      url.includes('/api/v1/auth/refresh')
    if (!request || request._toolMeshRetried || authEndpoint) {
      return Promise.reject(withReadableMessage(error))
    }

    request._toolMeshRetried = true
    try {
      refreshRequest ??= apiClient
        .post<{ accessToken: string }>('/api/v1/auth/refresh', {})
        .then(({ data }) => data.accessToken)
        .finally(() => {
          refreshRequest = null
        })
      const accessToken = await refreshRequest
      useAuthStore.getState().setToken(accessToken)
      request.headers.Authorization = `Bearer ${accessToken}`
      return await apiClient(request)
    } catch (refreshError) {
      useAuthStore.getState().clearSession()
      return Promise.reject(withReadableMessage(refreshError))
    }
  },
)
