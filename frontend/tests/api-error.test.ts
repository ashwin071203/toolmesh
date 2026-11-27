import { AxiosError, AxiosHeaders } from 'axios'
import { describe, expect, it } from 'vitest'
import { z } from 'zod'
import { getErrorMessage } from '../src/shared/apiError'

function httpError(status: number, data: unknown) {
  const config = { headers: new AxiosHeaders() }
  return new AxiosError('Request failed', 'ERR_BAD_REQUEST', config, null, {
    status,
    statusText: '',
    headers: {},
    config,
    data,
  })
}

describe('getErrorMessage', () => {
  it('returns the first client-side validation message instead of raw JSON', () => {
    const result = z.object({ firstName: z.string().min(1, 'First name is required.') }).safeParse({ firstName: '' })
    expect(getErrorMessage(result.error, 'fallback')).toBe('First name is required.')
  })

  it('uses the first server validation error', () => {
    const error = httpError(400, {
      title: 'One or more validation errors occurred.',
      errors: { Password: ['Password must be at least 8 characters.'] },
    })
    expect(getErrorMessage(error, 'fallback')).toBe('Password must be at least 8 characters.')
  })

  it('explains invalid credentials and duplicate accounts', () => {
    expect(getErrorMessage(httpError(401, { title: 'Invalid email or password.' }), 'fallback')).toBe(
      'Invalid email or password.',
    )
    expect(
      getErrorMessage(httpError(409, { title: 'An account with this email already exists.', detail: 'Sign in instead.' }), 'fallback'),
    ).toBe('An account with this email already exists. Sign in instead.')
  })

  it('explains rate limiting even without a body', () => {
    expect(getErrorMessage(httpError(429, ''), 'fallback')).toMatch(/Too many attempts/)
  })

  it('falls back for generic titles and reports an unreachable API', () => {
    expect(getErrorMessage(httpError(409, { title: 'Conflict', detail: 'Conflict' }), 'Account creation failed.')).toBe(
      'Account creation failed.',
    )
    const network = new AxiosError('Network Error', 'ERR_NETWORK')
    expect(getErrorMessage(network, 'fallback')).toMatch(/Cannot reach the ToolMesh API/)
  })
})
