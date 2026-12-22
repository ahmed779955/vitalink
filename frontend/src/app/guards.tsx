import type { ReactNode } from 'react'
import { Navigate, useLocation } from 'react-router-dom'
import { useAuth } from './auth'
import type { Role } from '../api/types'
import { Spinner } from '../components/ui/States'

export function homeFor(role: Role): string {
  switch (role) {
    case 'Doctor':
      return '/'
    case 'Patient':
      return '/me'
    case 'Caregiver':
      return '/care'
  }
}

export function RequireAuth({ children }: { children: ReactNode }) {
  const { isAuthenticated, isLoading } = useAuth()
  const location = useLocation()
  if (isLoading) return <Spinner label="..." />
  if (!isAuthenticated) return <Navigate to="/login" replace state={{ from: location.pathname }} />
  return <>{children}</>
}

/** UX-only guard: the backend enforces every rule, this just avoids dead-end screens. */
export function RequireRole({ roles, children }: { roles: Role[]; children: ReactNode }) {
  const { user } = useAuth()
  if (!user) return <Navigate to="/login" replace />
  if (!roles.includes(user.role)) return <Navigate to={homeFor(user.role)} replace />
  return <>{children}</>
}
