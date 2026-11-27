import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect, useState } from 'react'
import { z } from 'zod'
import { getErrorMessage } from '../../../shared/apiError'
import { useAuthStore } from '../authStore'
import {
  getProfile,
  login,
  logout,
  refreshSession,
  register,
  requestEmailVerification,
  requestPasswordReset,
  resetPassword,
  updateProfile,
  verifyEmail,
} from '../services/auth'
import type { AuthMode, LoginValues, RegisterValues } from '../components/IdentityPanel'

// Login only checks that fields are present; the password length rule belongs to
// registration and must not block accounts that predate it.
const loginSchema = z.object({
  email: z.string().trim().min(1, 'Enter your email address.').email('Enter a valid email address.'),
  password: z.string().min(1, 'Enter your password.'),
})

const registerSchema = z.object({
  firstName: z.string().trim().min(1, 'First name is required.').max(100, 'First name is too long.'),
  lastName: z.string().trim().min(1, 'Last name is required.').max(100, 'Last name is too long.'),
  email: z.string().trim().min(1, 'Enter your email address.').email('Enter a valid email address.'),
  password: z
    .string()
    .min(8, 'Password must be at least 8 characters.')
    .max(128, 'Password must be at most 128 characters.'),
})

export function useAuthentication() {
  const queryClient = useQueryClient()
  const { token, user, setSession, setUser, clearSession } = useAuthStore()
  const [authMode, setAuthMode] = useState<AuthMode>('login')
  const [resetToken, setResetToken] = useState<string | null>(() =>
    typeof window === 'undefined' ? null : new URLSearchParams(window.location.search).get('reset-password'),
  )
  const [message, setMessage] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)

  const profile = useQuery({
    queryKey: ['profile', token],
    queryFn: () => getProfile(token ?? ''),
    enabled: Boolean(token),
  })

  useEffect(() => {
    if (token) {
      return
    }

    let active = true
    void refreshSession()
      .then((session) => {
        if (active) {
          setSession(session)
        }
      })
      .catch(() => {
        if (active) {
          clearSession()
        }
      })

    return () => {
      active = false
    }
  }, [clearSession, setSession, token])

  useEffect(() => {
    const url = new URL(window.location.href)
    const verificationToken = url.searchParams.get('verify-email')
    if (url.searchParams.has('reset-password')) {
      url.searchParams.delete('reset-password')
      window.history.replaceState(null, '', url)
    }

    if (verificationToken) {
      url.searchParams.delete('verify-email')
      window.history.replaceState(null, '', url)
      void verifyEmail(verificationToken)
        .then(() => {
          if (user) {
            setUser({ ...user, isEmailVerified: true })
          }
          setMessage('Your email address has been verified.')
        })
        .catch(() => setError('This verification link is invalid or has expired.'))
    }
  }, [setUser, user])

  const handleLogin = async (values: LoginValues) => {
    setError(null)
    setMessage(null)
    try {
      const parsed = loginSchema.parse(values)
      setSession(await login(parsed.email, parsed.password))
    } catch (reason) {
      setError(getErrorMessage(reason, 'Sign in failed. Check your email and password and try again.'))
    }
  }

  const handleRegister = async (values: RegisterValues) => {
    setError(null)
    setMessage(null)
    try {
      const parsed = registerSchema.parse(values)
      const session = await register({
        firstName: parsed.firstName,
        lastName: parsed.lastName,
        email: parsed.email,
        password: parsed.password,
      })
      setSession(session)
      if (!session.user.isEmailVerified) {
        try {
          await requestEmailVerification()
          setMessage('Account created. Check your email for a verification link.')
        } catch {
          setError('Account created, but the verification email could not be sent. Try resending it after signing in.')
        }
      }
    } catch (reason) {
      setError(getErrorMessage(reason, 'Account creation failed. Please try again.'))
    }
  }

  const handleRequestPasswordReset = async (email: string) => {
    setError(null)
    setMessage(null)
    try {
      await requestPasswordReset(email)
      setMessage('If the address is registered, a password reset email has been sent.')
    } catch (reason) {
      setError(getErrorMessage(reason, 'The password reset email could not be sent. Please try again later.'))
    }
  }

  const handleResetPassword = async (password: string) => {
    if (!resetToken) {
      setError('The password reset link is invalid or expired.')
      return
    }

    setError(null)
    try {
      await resetPassword(resetToken, password)
      setResetToken(null)
      setAuthMode('login')
      setMessage('Your password was reset. Sign in with your new password.')
    } catch {
      setError('The password reset link is invalid or expired, or the password could not be updated.')
    }
  }

  const handleSendEmailVerification = async () => {
    setError(null)
    setMessage(null)
    try {
      await requestEmailVerification()
      setMessage('A verification link has been sent to your email address.')
    } catch {
      setError('The verification email could not be sent. Check the email service and try again.')
    }
  }

  const handleUpdateProfile = async (input: { firstName: string; lastName: string }) => {
    setError(null)
    setMessage(null)
    try {
      const updatedProfile = await updateProfile(token ?? '', {
        firstName: input.firstName.trim(),
        lastName: input.lastName.trim(),
      })
      setUser(updatedProfile)
      queryClient.setQueryData(['profile', token], updatedProfile)
      setMessage('Your profile was updated.')
    } catch {
      setError('Your profile could not be updated. Check the names and try again.')
    }
  }

  const handleLogout = async () => {
    setError(null)
    setMessage(null)
    try {
      await logout()
    } catch {
      // The local session is cleared regardless; the refresh cookie expires on its own.
    }
    clearSession()
    queryClient.clear()
    setAuthMode('login')
  }

  const changeAuthMode = (mode: AuthMode) => {
    setError(null)
    setMessage(null)
    setAuthMode(mode)
  }

  return {
    authMode,
    error,
    handleLogout,
    handleLogin,
    handleRegister,
    handleRequestPasswordReset,
    handleResetPassword,
    handleSendEmailVerification,
    handleUpdateProfile,
    message,
    profile: profile.data,
    resetToken,
    setAuthMode: changeAuthMode,
    token,
    user,
  }
}
