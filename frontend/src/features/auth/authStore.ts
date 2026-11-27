import { create } from 'zustand'
import type { AuthResult, UserProfile } from '../../shared/types'

interface AuthState {
  token: string | null
  user: UserProfile | null
  setSession: (session: AuthResult) => void
  setToken: (token: string) => void
  setUser: (user: UserProfile) => void
  clearSession: () => void
}

const storageKey = 'toolmesh-auth'

const readStoredSession = (): { token: string | null; user: UserProfile | null } => {
  if (typeof window === 'undefined') {
    return { token: null, user: null }
  }

  const raw = window.localStorage.getItem(storageKey)
  if (!raw) {
    return { token: null, user: null }
  }

  try {
    return JSON.parse(raw) as { token: string | null; user: UserProfile | null }
  } catch {
    return { token: null, user: null }
  }
}

const initial = readStoredSession()

export const useAuthStore = create<AuthState>((set) => ({
  token: initial.token,
  user: initial.user,
  setSession: (session) => {
    const next = { token: session.accessToken, user: session.user }
    if (typeof window !== 'undefined') {
      window.localStorage.setItem(storageKey, JSON.stringify(next))
    }
    set(next)
  },
  setToken: (token) => {
    set((state) => ({ token, user: state.user }))
    if (typeof window !== 'undefined') {
      const current = JSON.parse(window.localStorage.getItem(storageKey) ?? '{}')
      window.localStorage.setItem(storageKey, JSON.stringify({ token, user: current.user ?? null }))
    }
  },
  setUser: (user) => {
    set((state) => ({
      user,
      token: state.token,
    }))
    if (typeof window !== 'undefined') {
      const current = JSON.parse(window.localStorage.getItem(storageKey) ?? '{}')
      window.localStorage.setItem(storageKey, JSON.stringify({ token: current.token ?? null, user }))
    }
  },
  clearSession: () => {
    if (typeof window !== 'undefined') {
      window.localStorage.removeItem(storageKey)
    }
    set({ token: null, user: null })
  },
}))
