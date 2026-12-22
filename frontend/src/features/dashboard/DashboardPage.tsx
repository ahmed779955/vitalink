import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useTranslation } from 'react-i18next'
import { Link } from 'react-router-dom'
import { AlertTriangle, BellRing, MonitorSmartphone, Users } from 'lucide-react'
import { alertsApi, dashboardApi } from '../../api/endpoints'
import type { AlertListItem } from '../../api/types'
import { Card, CardHeader } from '../../components/ui/Card'
import { RiskBadge, StatusBadge } from '../../components/ui/Badge'
import { Button } from '../../components/ui/Button'
import { EmptyState, ErrorState, Skeleton } from '../../components/ui/States'
import { Ltr } from '../../components/Ltr'
import { formatDateTime, relativeParts } from '../../lib/format'
import { useErrorText } from '../../app/useErrorText'

function Kpi({ label, value, hint, tone }: { label: string; value: number | string; hint?: string; tone: string }) {
  return (
    <Card className="card-body">
      <p className="text-xs font-semibold text-slate-500">{label}</p>
      <p className={`mt-1 text-3xl font-bold ${tone}`}>
        <Ltr>{value}</Ltr>
      </p>
      {hint && <p className="mt-1 text-xs text-slate-500">{hint}</p>}
    </Card>
  )
}

function RelativeTime({ value }: { value?: string | null }) {
  const { t } = useTranslation()
  const parts = relativeParts(value)
  if (!parts) return <span className="text-slate-400">{t('common.never')}</span>
  if (parts.unit === 'now') return <span>{t('common.now')}</span>
  return <span>{t(`common.${parts.unit}`, { count: parts.count })}</span>
}

export function DashboardPage() {
  const { t } = useTranslation()
  const errorText = useErrorText()
  const queryClient = useQueryClient()

  const summary = useQuery({
    queryKey: ['dashboard', 'summary'],
    queryFn: dashboardApi.summary,
    refetchInterval: 8000,
  })

  const acknowledge = useMutation({
    mutationFn: (alertId: string) => alertsApi.acknowledge(alertId),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ['dashboard'] })
      void queryClient.invalidateQueries({ queryKey: ['alerts'] })
    },
  })

  if (summary.isLoading) {
    return (
      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
        {Array.from({ length: 4 }).map((_, index) => (
          <Skeleton key={index} className="h-24" />
        ))}
      </div>
    )
  }

  if (summary.isError || !summary.data) {
    return <ErrorState message={errorText(summary.error)} onRetry={() => void summary.refetch()} />
  }

  const data = summary.data
  const risk = data.patientsByRisk
  const riskTotal = Math.max(1, risk.normal + risk.warning + risk.critical + risk.unknown)

  return (
    <div className="flex flex-col gap-6">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h1 className="text-xl font-bold text-slate-900">{t('dashboard.title')}</h1>
        <p className="text-xs text-slate-500">
          {t('dashboard.lastMeasurement')}: <RelativeTime value={data.lastMeasurementAt} />
        </p>
      </div>

      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <Kpi label={t('dashboard.patients')} value={data.patientsCount} tone="text-slate-900" />
        <Kpi label={t('dashboard.criticalAlerts')} value={data.activeAlerts.critical} tone="text-risk-critical" />
        <Kpi label={t('dashboard.warningAlerts')} value={data.activeAlerts.warning} tone="text-risk-warning" />
        <Kpi
          label={t('dashboard.devices')}
          value={`${data.devices.online}/${data.devices.total}`}
          hint={`${t('risk.Unknown')}: ${data.devices.offline}`}
          tone="text-primary-800"
        />
      </div>

      <div className="grid gap-6 lg:grid-cols-3">
        <Card className="lg:col-span-1">
          <CardHeader title={t('dashboard.riskDistribution')} />
          <div className="card-body flex flex-col gap-3">
            {(
              [
                ['Normal', risk.normal, 'bg-risk-normal'],
                ['Warning', risk.warning, 'bg-risk-warning'],
                ['Critical', risk.critical, 'bg-risk-critical'],
                ['Unknown', risk.unknown, 'bg-slate-400'],
              ] as const
            ).map(([key, count, color]) => (
              <div key={key}>
                <div className="mb-1 flex items-center justify-between text-sm">
                  <span className="font-semibold text-slate-700">{t(`risk.${key}`)}</span>
                  <Ltr>{count}</Ltr>
                </div>
                <div className="h-2 w-full rounded-full bg-slate-100">
                  <div className={`h-2 rounded-full ${color}`} style={{ width: `${(count / riskTotal) * 100}%` }} />
                </div>
              </div>
            ))}
            <Link to="/patients" className="mt-2 text-sm font-semibold text-primary-700 hover:underline">
              {t('nav.patients')}
            </Link>
          </div>
        </Card>

        <Card className="lg:col-span-2">
          <CardHeader
            title={t('dashboard.recentAlerts')}
            action={
              <Link to="/alerts" className="text-sm font-semibold text-primary-700 hover:underline">
                {t('nav.alerts')}
              </Link>
            }
          />
          {data.recentAlerts.length === 0 ? (
            <EmptyState />
          ) : (
            <ul className="divide-y divide-slate-100">
              {data.recentAlerts.map((alert: AlertListItem) => (
                <li key={alert.alertId} className="flex flex-wrap items-center gap-3 px-4 py-3 sm:px-5">
                  <div className="min-w-0 flex-1">
                    <p className="truncate text-sm font-semibold text-slate-900">{alert.patientName}</p>
                    <p className="truncate text-xs text-slate-500">
                      <Ltr>{alert.alertType}</Ltr> · {formatDateTime(alert.openedAt)}
                    </p>
                  </div>
                  <RiskBadge level={alert.severity === 'Critical' ? 'Critical' : 'Warning'} />
                  <StatusBadge status={alert.status} />
                  {alert.status === 'Active' && (
                    <Button
                      size="sm"
                      variant="secondary"
                      onClick={() => acknowledge.mutate(alert.alertId)}
                      disabled={acknowledge.isPending}
                    >
                      <BellRing size={14} aria-hidden />
                      {t('risk.Warning') === '' ? '' : ''}
                      {alert.acknowledgedByMe ? '✓' : ''}
                      {t('common.save')}
                    </Button>
                  )}
                </li>
              ))}
            </ul>
          )}
        </Card>
      </div>

      <div className="grid gap-4 sm:grid-cols-3">
        <Card className="card-body flex items-center gap-3">
          <Users className="text-primary-700" aria-hidden />
          <span className="text-sm font-semibold text-slate-700">{t('dashboard.patients')}</span>
        </Card>
        <Card className="card-body flex items-center gap-3">
          <AlertTriangle className="text-risk-warning" aria-hidden />
          <span className="text-sm font-semibold text-slate-700">{t('dashboard.attention')}</span>
        </Card>
        <Card className="card-body flex items-center gap-3">
          <MonitorSmartphone className="text-primary-700" aria-hidden />
          <span className="text-sm font-semibold text-slate-700">{t('dashboard.devices')}</span>
        </Card>
      </div>
    </div>
  )
}
