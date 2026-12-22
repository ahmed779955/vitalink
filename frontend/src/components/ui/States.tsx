import type { ReactNode } from 'react'
import { useTranslation } from 'react-i18next'
import { AlertCircle, Inbox, Loader2 } from 'lucide-react'
import { Button } from './Button'

export function Spinner({ label }: { label?: string }) {
  return (
    <span className="inline-flex items-center gap-2 text-sm text-slate-600">
      <Loader2 className="animate-spin" size={18} aria-hidden />
      {label}
    </span>
  )
}

export function Skeleton({ className = 'h-6 w-full' }: { className?: string }) {
  return <div className={`animate-pulse rounded-md bg-slate-200 ${className}`} aria-hidden />
}

export function EmptyState({ title, body, action }: { title?: string; body?: string; action?: ReactNode }) {
  const { t } = useTranslation()
  return (
    <div className="flex flex-col items-center gap-2 px-4 py-10 text-center">
      <Inbox className="text-slate-400" size={32} aria-hidden />
      <p className="font-semibold text-slate-800">{title ?? t('common.emptyTitle')}</p>
      <p className="max-w-sm text-sm text-slate-600">{body ?? t('common.emptyBody')}</p>
      {action}
    </div>
  )
}

export function ErrorState({ message, onRetry }: { message?: string; onRetry?: () => void }) {
  const { t } = useTranslation()
  return (
    <div className="flex flex-col items-center gap-3 px-4 py-10 text-center" role="alert">
      <AlertCircle className="text-risk-critical" size={32} aria-hidden />
      <p className="font-semibold text-slate-800">{t('common.errorTitle')}</p>
      <p className="max-w-sm text-sm text-slate-600">{message ?? t('common.errorBody')}</p>
      {onRetry && (
        <Button variant="secondary" onClick={onRetry}>
          {t('common.retry')}
        </Button>
      )}
    </div>
  )
}
