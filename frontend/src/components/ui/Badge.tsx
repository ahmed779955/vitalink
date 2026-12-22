import { clsx } from 'clsx'
import { AlertTriangle, CircleAlert, CircleCheck, CircleHelp } from 'lucide-react'
import { useTranslation } from 'react-i18next'

const riskStyles: Record<string, { className: string; Icon: typeof CircleCheck }> = {
  Normal: { className: 'bg-green-50 text-risk-normal border-green-200', Icon: CircleCheck },
  Warning: { className: 'bg-amber-50 text-risk-warning border-amber-200', Icon: AlertTriangle },
  Critical: { className: 'bg-red-50 text-risk-critical border-red-200', Icon: CircleAlert },
  Unknown: { className: 'bg-slate-50 text-risk-unknown border-slate-200', Icon: CircleHelp },
}

/** Colour + icon + Arabic text: status is never conveyed by colour alone. */
export function RiskBadge({ level }: { level?: string | null }) {
  const { t } = useTranslation()
  const key = level && level in riskStyles ? level : 'Unknown'
  const { className, Icon } = riskStyles[key]
  return (
    <span className={clsx('inline-flex items-center gap-1 rounded-full border px-2.5 py-1 text-xs font-semibold', className)}>
      <Icon size={14} aria-hidden />
      {t(`risk.${key}`)}
    </span>
  )
}

const statusStyles: Record<string, string> = {
  Active: 'bg-red-50 text-risk-critical border-red-200',
  Acknowledged: 'bg-amber-50 text-risk-warning border-amber-200',
  Resolved: 'bg-green-50 text-risk-normal border-green-200',
  AutoClosed: 'bg-slate-50 text-slate-600 border-slate-200',
  Cancelled: 'bg-slate-50 text-slate-600 border-slate-200',
  Online: 'bg-green-50 text-risk-normal border-green-200',
  Offline: 'bg-slate-50 text-slate-600 border-slate-200',
  Unknown: 'bg-slate-50 text-slate-600 border-slate-200',
}

export function StatusBadge({ status }: { status: string }) {
  return (
    <span className={clsx('inline-flex items-center rounded-full border px-2.5 py-1 text-xs font-semibold',
      statusStyles[status] ?? statusStyles.Unknown)}>
      {status}
    </span>
  )
}
