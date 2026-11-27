import { LogIn, ShieldCheck, UserCircle2 } from 'lucide-react'
import { useState } from 'react'
import { useForm } from 'react-hook-form'
import type { UserProfile } from '../../../shared/types'

export type AuthMode = 'login' | 'register'
export type LoginValues = { email: string; password: string }
export type RegisterValues = { firstName: string; lastName: string; email: string; password: string }

interface IdentityPanelProps {
  authMode: AuthMode
  onAuthModeChange: (mode: AuthMode) => void
  onLogin: (values: LoginValues) => Promise<void>
  onRegister: (values: RegisterValues) => Promise<void>
  onRequestPasswordReset: (email: string) => Promise<void>
  onResetPassword: (password: string) => Promise<void>
  onRequestEmailVerification: () => Promise<void>
  onUpdateProfile: (input: { firstName: string; lastName: string }) => Promise<void>
  profile: UserProfile | undefined
  resetToken: string | null
  message: string | null
  error: string | null
  signedIn: boolean
  user: UserProfile | null
}

export function IdentityPanel({
  authMode,
  onAuthModeChange,
  onLogin,
  onRegister,
  onRequestPasswordReset,
  onResetPassword,
  onRequestEmailVerification,
  onUpdateProfile,
  profile,
  resetToken,
  message,
  error,
  signedIn,
  user,
}: IdentityPanelProps) {
  return (
    <section className="card identity-panel">
      <div className="panel-header">
        <div className="panel-icon">
          <ShieldCheck aria-hidden="true" size={18} />
        </div>
        <div>
          <p className="eyebrow smaller">Identity</p>
          <h2>Authentication and workspace access</h2>
        </div>
      </div>

      {!signedIn ? (
        <div>
          {error ? <p className="alert alert-danger" role="alert">{error}</p> : null}
          {message ? <p className="alert alert-info" role="status">{message}</p> : null}
          {resetToken ? (
            <ResetPasswordForm onSubmit={onResetPassword} />
          ) : (
            <>
              <div className="segment-toggle" role="tablist" aria-label="Authentication mode">
                <button
                  type="button"
                  className={authMode === 'login' ? 'is-active' : ''}
                  onClick={() => onAuthModeChange('login')}
                >
                  <LogIn aria-hidden="true" size={15} />
                  Login
                </button>
                <button
                  type="button"
                  className={authMode === 'register' ? 'is-active' : ''}
                  onClick={() => onAuthModeChange('register')}
                >
                  <UserCircle2 aria-hidden="true" size={15} />
                  Register
                </button>
              </div>

              {authMode === 'login' ? (
                <LoginForm onSubmit={onLogin} onRequestPasswordReset={onRequestPasswordReset} />
              ) : (
                <RegisterForm onSubmit={onRegister} />
              )}
            </>
          )}
        </div>
      ) : (
        <div className="account-summary">
          <div>
            <p className="eyebrow smaller">Signed in</p>
            <h3>{profile ? `${profile.firstName} ${profile.lastName}` : 'Loading profile…'}</h3>
          </div>
          <div className="profile-meta">
            <span>{profile?.email ?? user?.email ?? 'Workspace user'}</span>
            <span>{user?.isEmailVerified ? 'Email verified' : 'Email not verified'}</span>
          </div>
          {error ? <p className="alert alert-danger" role="alert">{error}</p> : null}
          {message ? <p className="alert alert-info" role="status">{message}</p> : null}
          {user && !user.isEmailVerified ? (
            <button type="button" className="btn btn-outline-primary mt-3" onClick={() => void onRequestEmailVerification()}>
              Resend verification email
            </button>
          ) : null}
          {profile ? (
            <ProfileEditForm
              profile={profile}
              onSubmit={onUpdateProfile}
            />
          ) : null}
        </div>
      )}
    </section>
  )
}

function ProfileEditForm({
  profile,
  onSubmit,
}: {
  profile: UserProfile
  onSubmit: (input: { firstName: string; lastName: string }) => Promise<void>
}) {
  const form = useForm<{ firstName: string; lastName: string }>({
    defaultValues: {
      firstName: profile.firstName,
      lastName: profile.lastName,
    },
  })

  return (
    <form
      className="auth-form mt-3"
      onSubmit={form.handleSubmit(async (values) => onSubmit(values))}
    >
      <div className="row g-2">
        <div className="col-md-6">
          <label className="form-label" htmlFor="profile-first-name">First name</label>
          <input
            id="profile-first-name"
            className="form-control"
            maxLength={100}
            required
            {...form.register('firstName')}
          />
        </div>
        <div className="col-md-6">
          <label className="form-label" htmlFor="profile-last-name">Last name</label>
          <input
            id="profile-last-name"
            className="form-control"
            maxLength={100}
            required
            {...form.register('lastName')}
          />
        </div>
      </div>
      <button type="submit" className="btn btn-sm btn-outline-primary mt-2" disabled={form.formState.isSubmitting}>
        {form.formState.isSubmitting ? 'Saving…' : 'Save profile'}
      </button>
    </form>
  )
}

function LoginForm({
  onSubmit,
  onRequestPasswordReset,
}: {
  onSubmit: (values: LoginValues) => Promise<void>
  onRequestPasswordReset: (email: string) => Promise<void>
}) {
  const form = useForm<LoginValues>({ defaultValues: { email: '', password: '' } })
  const [showPasswordReset, setShowPasswordReset] = useState(false)
  const resetForm = useForm<{ email: string }>({ defaultValues: { email: '' } })

  return (
    <>
      <form
        className="auth-form"
        onSubmit={form.handleSubmit(async (values) => {
          await onSubmit(values)
        })}
      >
        <div className="form-floating mb-3">
          <input id="login-email" type="email" autoComplete="email" className="form-control" {...form.register('email')} placeholder="name@example.com" />
          <label htmlFor="login-email">Email</label>
        </div>
        <div className="form-floating mb-3">
          <input
            id="login-password"
            type="password"
            autoComplete="current-password"
            className="form-control"
            {...form.register('password')}
            placeholder="Password"
          />
          <label htmlFor="login-password">Password</label>
        </div>
        <button type="submit" className="btn btn-primary w-100" disabled={form.formState.isSubmitting}>
          {form.formState.isSubmitting ? 'Signing in…' : 'Sign in'}
        </button>
      </form>
      <button
        type="button"
        className="btn btn-link px-0"
        onClick={() => setShowPasswordReset((shown) => !shown)}
      >
        Forgot password?
      </button>
      {showPasswordReset ? (
        <form
          className="auth-form mt-2"
          onSubmit={resetForm.handleSubmit(async ({ email }) => onRequestPasswordReset(email))}
        >
          <div className="form-floating mb-3">
            <input id="reset-email" type="email" className="form-control" {...resetForm.register('email')} placeholder="name@example.com" />
            <label htmlFor="reset-email">Account email</label>
          </div>
          <button type="submit" className="btn btn-outline-primary w-100">
            Send password reset link
          </button>
        </form>
      ) : null}
    </>
  )
}

function ResetPasswordForm({ onSubmit }: { onSubmit: (password: string) => Promise<void> }) {
  const form = useForm<{ password: string; confirmPassword: string }>({
    defaultValues: { password: '', confirmPassword: '' },
  })

  return (
    <form
      className="auth-form"
      onSubmit={form.handleSubmit(async ({ password, confirmPassword }) => {
        if (password.length < 8 || password.length > 128) {
          form.setError('password', { message: 'Password must be 8-128 characters.' })
          return
        }
        if (password !== confirmPassword) {
          form.setError('confirmPassword', { message: 'Passwords do not match.' })
          return
        }
        await onSubmit(password)
      })}
    >
      <div className="form-floating mb-3">
        <input id="reset-new-password" type="password" className="form-control" {...form.register('password')} placeholder="New password" />
        <label htmlFor="reset-new-password">New password</label>
      </div>
      <div className="form-floating mb-3">
        <input id="reset-confirm-password" type="password" className="form-control" {...form.register('confirmPassword')} placeholder="Confirm password" />
        <label htmlFor="reset-confirm-password">Confirm password</label>
      </div>
      {form.formState.errors.password ? <p className="text-danger">{form.formState.errors.password.message}</p> : null}
      {form.formState.errors.confirmPassword ? <p className="text-danger">{form.formState.errors.confirmPassword.message}</p> : null}
      <button type="submit" className="btn btn-primary w-100">
        Reset password
      </button>
    </form>
  )
}

function RegisterForm({
  onSubmit,
}: {
  onSubmit: (values: RegisterValues) => Promise<void>
}) {
  const form = useForm<RegisterValues>({
    defaultValues: {
      firstName: '',
      lastName: '',
      email: '',
      password: '',
    },
  })

  return (
    <form
      className="auth-form"
      onSubmit={form.handleSubmit(async (values) => {
        await onSubmit(values)
      })}
    >
      <div className="row g-3 mb-3">
        <div className="col-md-6">
          <div className="form-floating">
            <input id="register-first-name" autoComplete="given-name" maxLength={100} className="form-control" {...form.register('firstName')} placeholder="First name" />
            <label htmlFor="register-first-name">First name</label>
          </div>
        </div>
        <div className="col-md-6">
          <div className="form-floating">
            <input id="register-last-name" autoComplete="family-name" maxLength={100} className="form-control" {...form.register('lastName')} placeholder="Last name" />
            <label htmlFor="register-last-name">Last name</label>
          </div>
        </div>
      </div>

      <div className="form-floating mb-3">
        <input id="register-email" type="email" autoComplete="email" className="form-control" {...form.register('email')} placeholder="name@example.com" />
        <label htmlFor="register-email">Email</label>
      </div>
      <div className="form-floating mb-3">
        <input
          id="register-password"
          type="password"
          autoComplete="new-password"
          maxLength={128}
          className="form-control"
          {...form.register('password')}
          placeholder="Password"
        />
        <label htmlFor="register-password">Password (at least 8 characters)</label>
      </div>
      <button type="submit" className="btn btn-primary w-100" disabled={form.formState.isSubmitting}>
        {form.formState.isSubmitting ? 'Creating account…' : 'Create account'}
      </button>
    </form>
  )
}
