import axios from 'axios'
import { ZodError } from 'zod'

type ProblemBody = {
  title?: string
  detail?: string
  errors?: Record<string, string[] | string>
}

const genericTitles = new Set(['Bad Request', 'Conflict', 'Unauthorized', 'Forbidden', 'Not Found', 'One or more validation errors occurred.'])

/**
 * Converts any thrown value into a short sentence that is safe to show a user:
 * client-side validation issues, server ProblemDetails / validation errors,
 * rate limiting, and an unreachable API.
 */
export function getErrorMessage(reason: unknown, fallback: string): string {
  if (reason instanceof ZodError) {
    return reason.issues[0]?.message ?? fallback
  }

  if (axios.isAxiosError(reason)) {
    if (!reason.response) {
      return 'Cannot reach the ToolMesh API. Check that the backend is running and try again.'
    }

    const status = reason.response.status
    const body = (reason.response.data ?? {}) as ProblemBody

    if (body.errors) {
      const first = Object.values(body.errors)
        .flatMap((value) => (Array.isArray(value) ? value : [value]))
        .find((value) => typeof value === 'string' && value.length > 0)
      if (first) return first
    }

    if (status === 429) {
      return body.title ?? 'Too many attempts. Please wait a minute and try again.'
    }

    if (body.title && !genericTitles.has(body.title)) {
      return body.detail ? `${body.title} ${body.detail}` : body.title
    }

    if (body.detail && !genericTitles.has(body.detail)) {
      return body.detail
    }

    if (status >= 500) {
      return 'The server hit an error. Please try again in a moment.'
    }
  }

  return fallback
}
