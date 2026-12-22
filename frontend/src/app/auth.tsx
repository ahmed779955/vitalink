import { createContext, useCallback, useContext, useEffect, useMemo, useState } from 'react'
import type { ReactNode } from 'react'
import { getToken, setToken, setUnauthorizedHandler } from '../api/client'
import { authApi } from '../api/endpoints'
import type { AuthUser } from '../api/types'

interface AuthState {
  user: AuthUser | null
  isAuthenticated: boolean
  isLoading: boolean
  login: (email: string, password: string) => Promise<AuthUser>
  logout: () => void
}

const AuthContext = createContext<AuthState | null>(null)

function decodeUser(token: string): AuthUser | null {
  // Only used to keep the session across a reload without an extra round trip;
  // every permission decision is still enforced by the backend.
  try {
    const payload = JSON.parse(atob(token.split('.')[1])) as Record<string, string>
    const role = (payload['http://schemas.microsoft.com/ws/2008/06/identity/claims/role'] ??
      payload.role) as AuthUser['role'] | undefined
    if (!role) return null
    return {
      id: Number(payload['http://schemas.xmlsoap.org/ws/2005/05/identity/claims/nameidentifier'] ?? payload.sub ?? 0),
      fullName: payload.fullName ?? payload.name ?? '',
      email: payload.email ?? '',
      role,
      patientId: null,
    }
  } catch {
    return null
  }
}

export function AuthProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<AuthUser | null>(() => {
    const token = getToken()
    return token ? decodeUser(token) : null
  })
  const [isLoading, setIsLoading] = useState(false)

  const logout = useCallback(() => {
    setToken(null)
    setUser(null)
  }, [])

  useEffect(() => {
    setUnauthorizedHandler(logout)
  }, [logout])

  const login = useCallback(async (email: string, password: string) => {
    setIsLoading(true)
    try {
      const response = await authApi.login(email, password)
      setToken(response.accessToken)
      setUser(response.user)
      return response.user
    } finally {
      setIsLoading(false)
    }
  }, [])

  const value = useMemo<AuthState>(
    () => ({ user, isAuthenticated: user !== null, isLoading, login, logout }),
    [user, isLoading, login, logout],
  )

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>
}

export function useAuth(): AuthState {
  const context = useContext(AuthContext)
  if (!context) throw new Error('useAuth must be used inside AuthProvider')
  return context
}
