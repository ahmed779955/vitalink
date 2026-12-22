import { useParams } from 'react-router-dom'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useTranslation } from 'react-i18next'
import { CheckCircle2, Cpu, Sparkles } from 'lucide-react'
import { alertsApi } from '../../api/endpoints'
import { useAuth } from '../../app/auth'
import { useErrorText } from '../../app/useErrorText'
import { Card, CardHeader } from '../../components/ui/Card'
import { Button } from '../../components/ui/Button'
import { RiskBadge, StatusBadge } from '../../components/ui/Badge'
import { ErrorState, Skeleton } from '../../components/ui/States'
import { Ltr } from '../../components/Ltr'
import { formatDateTime } from '../../lib/format'

export function AlertDetailPage() {
  const { id } = useParams()
  const alertId = id ?? ''
  const { t } = useTranslation()
  const { user } = useAuth()
  const errorText = useErrorText()
  const queryClient = useQueryClient()

  const detail = useQuery({ queryKey: ['alert', alertId], queryFn: () => alertsApi.detail(alertId) })

  const act = useMutation({
    mutationFn: async (action: 'acknowledge' | 'resolve') =>
      action === 'acknowledge' ? alertsApi.acknowledge(alertId) : alertsApi.resolve(alertId),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ['alert', alertId] })
      void queryClient.invalidateQueries({ queryKey: ['alerts'] })
      void queryClient.invalidateQueries({ queryKey: ['dashboard'] })
    },
  })

  if (detail.isLoading) return <Skeleton className="h-64" />
  if (detail.isError || !detail.data) {
    return <ErrorState message={errorText(detail.error)} onRetry={() => void detail.refetch()} />
  }

  const alert = detail.data
  const isOpen = alert.status === 'Active' || alert.status === 'Acknowledged'
  const isDoctor = user?.role === 'Doctor'

  return (
    <div className="flex flex-col gap-4">
      <Card className="card-body flex flex-wrap items-center gap-3">
        <div className="min-w-0 flex-1">
          <h1 className="text-lg font-bold text-slate-900">
            {alert.patientName} · <Ltr>{alert.alertType}</Ltr>
          </h1>
          <p className="text-xs text-slate-500">
            {formatDateTime(alert.openedAt)} · {alert.triggerKind === 'RuleFallback' ? 'قواعد احتياطية (الذكاء الاصطناعي غير متاح)' : alert.triggerKind === 'AiModel' ? 'تحليل بالذكاء الاصطناعي' : 'قواعد تجريبية'}
          </p>
        </div>
        <RiskBadge level={alert.severity === 'Critical' ? 'Critical' : 'Warning'} />
        <StatusBadge status={alert.status} />
      </Card>

      {isOpen && (
        <div className="flex flex-wrap gap-2">
          <Button variant="secondary" onClick={() => act.mutate('acknowledge')} disabled={act.isPending}>
            <CheckCircle2 size={16} aria-hidden />
            استلام التنبيه
          </Button>
          {isDoctor && (
            <Button onClick={() => act.mutate('resolve')} disabled={act.isPending}>
              تمت المعالجة
            </Button>
          )}
          {act.isError && <p className="text-sm text-risk-critical">{errorText(act.error)}</p>}
        </div>
      )}

      <Card>
        <CardHeader title="التحليل" subtitle="مصدر كل تحليل ونموذجه" />
        <div className="card-body flex flex-col gap-4">
          {[alert.lastAssessment, alert.triggerAssessment].filter(Boolean).map((assessment, index) =>
            assessment ? (
              <div key={`${assessment.assessmentId}-${index}`} className="rounded-lg border border-slate-200 p-3">
                <p className="flex items-center gap-2 text-sm font-semibold text-slate-800">
                  {assessment.source === 'AiModel' ? <Sparkles size={16} aria-hidden /> : <Cpu size={16} aria-hidden />}
                  {assessment.source === 'AiModel' ? 'تحليل تجريبي بالذكاء الاصطناعي' : 'قواعد تجريبية'}
                  <span className="text-xs font-normal text-slate-500">
                    <Ltr>{assessment.modelVersion}</Ltr>
                  </span>
                </p>
                <p className="mt-1 text-xs text-slate-600">
                  {assessment.riskLevel} · {formatDateTime(assessment.assessedAt)}
                  {assessment.riskScore !== null && (
                    <>
                      {' '}
                      · score <Ltr>{assessment.riskScore}</Ltr>
                    </>
                  )}
                </p>
                {assessment.explanation && (
                  <p className="mt-1 whitespace-pre-wrap text-xs text-slate-700">{assessment.explanation}</p>
                )}
                {assessment.qualityFlag && (
                  <p className="mt-1 text-xs font-semibold text-risk-warning">تم تعليمها كقراءة غير موثوقة (qualityFlag)</p>
                )}
              </div>
            ) : null,
          )}
        </div>
      </Card>

      <Card>
        <CardHeader title="المستلمون" />
        <ul className="divide-y divide-slate-100">
          {alert.recipients.map((recipient) => (
            <li key={recipient.userId} className="flex flex-wrap items-center gap-3 px-4 py-2 text-sm">
              <span className="font-semibold">{recipient.fullName}</span>
              <span className="text-xs text-slate-500">{t(`roles.${recipient.role}`, recipient.role)}</span>
              <span className="ms-auto text-xs text-slate-500">
                {recipient.acknowledgedAt ? 'تم الاستلام' : recipient.readAt ? 'تمت القراءة' : 'لم يُقرأ'}
              </span>
            </li>
          ))}
        </ul>
      </Card>

      <Card>
        <CardHeader title="أوامر الجهاز" subtitle="لا يتم التأكيد إلا من الجهاز نفسه" />
        {alert.hardwareCommands.length === 0 ? (
          <p className="card-body text-sm text-slate-500">لا توجد أوامر جهاز لهذا التنبيه.</p>
        ) : (
          <ul className="divide-y divide-slate-100">
            {alert.hardwareCommands.map((command) => (
              <li key={command.commandId} className="flex flex-wrap items-center gap-3 px-4 py-2 text-sm">
                <Ltr>{command.commandType}</Ltr>
                <StatusBadge status={command.status} />
                <span className="ms-auto text-xs text-slate-500">
                  {command.status === 'DeviceExecuted'
                    ? `تم التنفيذ ${formatDateTime(command.completedAt)}`
                    : 'لم يتم التأكيد من الجهاز'}
                </span>
              </li>
            ))}
          </ul>
        )}
      </Card>
    </div>
  )
}
