import type { AuthResult, UserProfile } from '../../../shared/types'
import { apiClient } from '../../../shared/apiClient'

export async function login(email: string, password: string): Promise<AuthResult> {
  const { data } = await apiClient.post<AuthResult>('/api/v1/auth/login', { email, password })
  return data
}

export async function register(input: {
  firstName: string
  lastName: string
  email: string
  password: string
}): Promise<AuthResult> {
  const { data } = await apiClient.post<AuthResult>('/api/v1/auth/register', input)
  return data
}

export async function getProfile(token: string): Promise<UserProfile> {
  const { data } = await apiClient.get<UserProfile>('/api/v1/auth/profile', {
    headers: {
      Authorization: `Bearer ${token}`,
    },
  })
  return data
}

export async function updateProfile(
  token: string,
  input: { firstName: string; lastName: string },
): Promise<UserProfile> {
  const { data } = await apiClient.put<UserProfile>('/api/v1/auth/profile', input, {
    headers: {
      Authorization: `Bearer ${token}`,
    },
  })
  return data
}

export async function logout(): Promise<void> {
  await apiClient.post('/api/v1/auth/logout')
}

export async function refreshSession(): Promise<AuthResult> {
  const { data } = await apiClient.post<AuthResult>('/api/v1/auth/refresh', {})
  return data
}

export async function requestEmailVerification(): Promise<void> {
  await apiClient.post('/api/v1/auth/email-verification')
}

export async function verifyEmail(token: string): Promise<void> {
  await apiClient.post('/api/v1/auth/email-verification/confirm', { token })
}

export async function requestPasswordReset(email: string): Promise<void> {
  await apiClient.post('/api/v1/auth/password-reset', { email })
}

export async function resetPassword(token: string, newPassword: string): Promise<void> {
  await apiClient.post('/api/v1/auth/password-reset/confirm', { token, newPassword })
}
