import type { ReactNode } from 'react'
import { Activity } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { NoticeBanner } from '../../components/NoticeBanner'

export function AuthLayout({ children }: { children: ReactNode }) {
  const { t } = useTranslation()
  return (
    <main className="flex min-h-screen items-center justify-center bg-surface-muted px-4 py-10">
      <div className="w-full max-w-md">
        <div className="mb-6 flex flex-col items-center gap-2 text-center">
          <span className="flex h-14 w-14 items-center justify-center rounded-2xl bg-primary-700 text-white">
            <Activity size={28} aria-hidden />
          </span>
          <h1 className="text-2xl font-bold text-slate-900">{t('common.appName')}</h1>
          <p className="text-sm text-slate-600">{t('common.tagline')}</p>
        </div>
        <div className="card card-body">{children}</div>
        <div className="mt-4">
          <NoticeBanner compact />
        </div>
      </div>
    </main>
  )
}
