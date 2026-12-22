import { useState } from 'react'
import type { ReactNode } from 'react'
import { NavLink, useNavigate } from 'react-router-dom'
import { useQuery } from '@tanstack/react-query'
import { useTranslation } from 'react-i18next'
import {
  Activity, Bell, LayoutDashboard, LogOut, Menu, MonitorSmartphone, UserRound, Users, X,
} from 'lucide-react'
import { useAuth } from '../auth'
import { alertsApi } from '../../api/endpoints'
import { NoticeBanner } from '../../components/NoticeBanner'
import { Ltr } from '../../components/Ltr'

interface NavItem {
  to: string
  label: string
  icon: typeof LayoutDashboard
  end?: boolean
}

function navFor(role: 'Doctor' | 'Patient' | 'Caregiver'): NavItem[] {
  if (role === 'Doctor') {
    return [
      { to: '/', label: 'nav.dashboard', icon: LayoutDashboard, end: true },
      { to: '/patients', label: 'nav.patients', icon: Users },
      { to: '/alerts', label: 'nav.alerts', icon: Bell },
      { to: '/devices', label: 'nav.devices', icon: MonitorSmartphone },
      { to: '/profile', label: 'nav.profile', icon: UserRound },
    ]
  }
  if (role === 'Patient') {
    return [
      { to: '/me', label: 'nav.myVitals', icon: Activity, end: true },
      { to: '/me/history', label: 'nav.myVitals', icon: LayoutDashboard },
      { to: '/me/alerts', label: 'nav.myAlerts', icon: Bell },
      { to: '/me/care-team', label: 'nav.careTeam', icon: Users },
      { to: '/profile', label: 'nav.profile', icon: UserRound },
    ]
  }
  return [
    { to: '/care', label: 'nav.care', icon: Users, end: true },
    { to: '/care/alerts', label: 'nav.alerts', icon: Bell },
    { to: '/profile', label: 'nav.profile', icon: UserRound },
  ]
}

export function AppLayout({ children }: { children: ReactNode }) {
  const { t } = useTranslation()
  const { user, logout } = useAuth()
  const navigate = useNavigate()
  const [menuOpen, setMenuOpen] = useState(false)

  const unread = useQuery({
    queryKey: ['alerts', 'unread', user?.role],
    queryFn: alertsApi.unreadCount,
    refetchInterval: 10_000,
    enabled: Boolean(user),
  })

  if (!user) return null
  const items = navFor(user.role)
  const alertsHome = user.role === 'Doctor' ? '/alerts' : user.role === 'Patient' ? '/me/alerts' : '/care/alerts'

  const nav = (
    <nav className="flex flex-col gap-1" aria-label="navigation">
      {items.map((item) => (
        <NavLink
          key={item.to + item.label}
          to={item.to}
          end={item.end}
          onClick={() => setMenuOpen(false)}
          className={({ isActive }) =>
            `flex min-h-11 items-center gap-3 rounded-lg px-3 py-2 text-sm font-semibold transition ${
              isActive ? 'bg-primary-50 text-primary-800' : 'text-slate-700 hover:bg-slate-100'
            }`
          }
        >
          <item.icon size={18} aria-hidden />
          {t(item.label)}
        </NavLink>
      ))}
    </nav>
  )

  return (
    <div className="min-h-screen bg-surface-muted">
      <header className="sticky top-0 z-20 border-b border-slate-200 bg-white">
        <div className="mx-auto flex max-w-content items-center gap-3 px-4 py-3">
          <button
            type="button"
            className="min-h-11 min-w-11 rounded-lg border border-slate-300 p-2 lg:hidden"
            onClick={() => setMenuOpen((open) => !open)}
            aria-label={menuOpen ? t('common.close') : t('common.search')}
            aria-expanded={menuOpen}
          >
            {menuOpen ? <X size={18} /> : <Menu size={18} />}
          </button>

          <span className="flex items-center gap-2 font-bold text-primary-800">
            <Activity size={20} aria-hidden />
            {t('common.appName')}
          </span>

          <div className="ms-auto flex items-center gap-3">
            <button
              type="button"
              onClick={() => navigate(alertsHome)}
              className="relative min-h-11 min-w-11 rounded-lg border border-slate-200 p-2 text-slate-700 hover:bg-slate-50"
              aria-label={t('nav.alerts')}
            >
              <Bell size={18} aria-hidden />
              {(unread.data?.unreadCount ?? 0) > 0 && (
                <span className="absolute -top-1 -end-1 flex h-5 min-w-5 items-center justify-center rounded-full bg-risk-critical px-1 text-[11px] font-bold text-white">
                  <Ltr>{unread.data?.unreadCount}</Ltr>
                </span>
              )}
            </button>
            <div className="hidden text-end sm:block">
              <p className="text-sm font-semibold text-slate-900">{user.fullName}</p>
              <p className="text-xs text-slate-500">{t(`roles.${user.role}`)}</p>
            </div>
            <button
              type="button"
              onClick={() => {
                logout()
                navigate('/login')
              }}
              className="flex min-h-11 items-center gap-2 rounded-lg px-3 text-sm font-semibold text-slate-600 hover:bg-slate-50"
            >
              <LogOut size={16} aria-hidden />
              <span className="hidden sm:inline">{t('common.logout')}</span>
            </button>
          </div>
        </div>
      </header>

      <div className="mx-auto flex max-w-content gap-6 px-4 py-6">
        <aside className="hidden w-56 shrink-0 lg:block">
          <div className="sticky top-20">{nav}</div>
        </aside>
        {menuOpen && (
          <div className="fixed inset-0 z-30 bg-slate-900/40 lg:hidden" onClick={() => setMenuOpen(false)}>
            <div className="absolute inset-y-0 end-0 w-64 bg-white p-4" onClick={(event) => event.stopPropagation()}>
              {nav}
            </div>
          </div>
        )}
        <main className="min-w-0 flex-1">
          {children}
          <footer className="mt-8">
            <NoticeBanner compact />
          </footer>
        </main>
      </div>
    </div>
  )
}
