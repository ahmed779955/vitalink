import { useMemo, useState } from 'react'
import { useParams } from 'react-router-dom'
import { useQuery } from '@tanstack/react-query'
import { useTranslation } from 'react-i18next'
import { patientsApi, alertsApi } from '../../api/endpoints'
import { useAuth } from '../../app/auth'
import { useErrorText } from '../../app/useErrorText'
import { Card, CardHeader } from '../../components/ui/Card'
import { RiskBadge, StatusBadge } from '../../components/ui/Badge'
import { EmptyState, ErrorState, Skeleton } from '../../components/ui/States'
import { Ltr } from '../../components/Ltr'
import { formatDateTime, ageFromDateOfBirth } from '../../lib/format'
import { VitalsCards } from './VitalsCards'
import { TrendChart } from './TrendChart'

type Tab = 'overview' | 'trends' | 'measurements' | 'alerts' | 'care' | 'devices'

const TAB_LABELS: Record<Tab, string> = {
  overview: 'نظرة عامة',
  trends: 'المؤشرات',
  measurements: 'القراءات',
  alerts: 'التنبيهات',
  care: 'فريق الرعاية',
  devices: 'الأجهزة',
}

export function PatientDetailPage({ readOnly = false }: { readOnly?: boolean }) {
  const { id } = useParams()
  const patientId = Number(id)
  const { t } = useTranslation()
  const errorText = useErrorText()
  const { user } = useAuth()
  const [tab, setTab] = useState<Tab>('overview')

  const detail = useQuery({ queryKey: ['patient', patientId], queryFn: () => patientsApi.detail(patientId) })
  const latest = useQuery({ queryKey: ['patient', patientId, 'latest'], queryFn: () => patientsApi.latest(patientId), refetchInterval: 10_000 })
  const series = useQuery({
    queryKey: ['patient', patientId, 'series'],
    queryFn: () => patientsApi.series(patientId, { maxPoints: 200 }),
  })
  const measurements = useQuery({
    queryKey: ['patient', patientId, 'measurements'],
    queryFn: () => patientsApi.measurements(patientId, { pageSize: 20 }),
  })
  const alerts = useQuery({
    queryKey: ['patient', patientId, 'alerts'],
    queryFn: () => alertsApi.list({ patientId, pageSize: 20 }),
  })

  const tabs = useMemo<Tab[]>(() => {
    const base: Tab[] = ['overview', 'trends', 'measurements', 'alerts']
    if (!readOnly) base.push('care', 'devices')
    return base
  }, [readOnly])

  if (detail.isLoading) {
    return (
      <div className="flex flex-col gap-3">
        <Skeleton className="h-16" />
        <Skeleton className="h-40" />
      </div>
    )
  }
  if (detail.isError || !detail.data) {
    return <ErrorState message={errorText(detail.error)} onRetry={() => void detail.refetch()} />
  }

  const patient = detail.data
  const showMedical = user?.role === 'Doctor' || user?.role === 'Patient'

  return (
    <div className="flex flex-col gap-4">
      <Card className="card-body flex flex-wrap items-center gap-4">
        <div className="min-w-0 flex-1">
          <h1 className="text-xl font-bold text-slate-900">{patient.fullName}</h1>
          <p className="text-sm text-slate-600">
            <Ltr>{ageFromDateOfBirth(patient.dateOfBirth) ?? patient.age}</Ltr> سنة ·{' '}
            {patient.gender === 'Male' ? 'ذكر' : 'أنثى'} · <Ltr>{patient.email}</Ltr>
          </p>
          {showMedical && patient.medicalHistory && (
            <p className="mt-1 text-xs text-slate-500">التاريخ المرضي: {patient.medicalHistory}</p>
          )}
        </div>
        <RiskBadge level={latest.data?.latestRiskLevel ?? null} />
      </Card>

      <div role="tablist" aria-label="tabs" className="flex flex-wrap gap-1 border-b border-slate-200">
        {tabs.map((item) => (
          <button
            key={item}
            role="tab"
            aria-selected={tab === item}
            onClick={() => setTab(item)}
            className={`min-h-11 rounded-t-lg px-4 text-sm font-semibold ${
              tab === item ? 'border-b-2 border-primary-700 text-primary-800' : 'text-slate-600 hover:text-slate-900'
            }`}
          >
            {TAB_LABELS[item]}
          </button>
        ))}
      </div>

      {tab === 'overview' && <VitalsCards latest={latest.data} />}

      {tab === 'trends' && <TrendChart series={series.data} title={t('dashboard.lastMeasurement')} />}

      {tab === 'measurements' && (
        <Card>
          <CardHeader title="القراءات" />
          {measurements.data && measurements.data.items.length === 0 && <EmptyState />}
          {measurements.data && measurements.data.items.length > 0 && (
            <div className="overflow-x-auto">
              <table className="table-base">
                <thead>
                  <tr>
                    <th>الوقت</th>
                    <th>المصدر</th>
                    <th>القيم</th>
                    <th>المخاطر</th>
                  </tr>
                </thead>
                <tbody>
                  {measurements.data.items.map((item) => (
                    <tr key={item.measurementId}>
                      <td className="whitespace-nowrap text-xs">{formatDateTime(item.measuredAtUtc)}</td>
                      <td className="text-xs">{item.source}</td>
                      <td>
                        <span className="flex flex-wrap gap-2 text-xs">
                          {item.values.map((value) => (
                            <span key={value.type} className="rounded bg-slate-100 px-2 py-0.5">
                              <Ltr>
                                {value.type}: {value.value} {value.unit}
                              </Ltr>
                            </span>
                          ))}
                        </span>
                      </td>
                      <td>
                        <RiskBadge level={item.riskLevel} />
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </Card>
      )}

      {tab === 'alerts' && (
        <Card>
          <CardHeader title="التنبيهات" />
          {alerts.data && alerts.data.items.length === 0 && <EmptyState />}
          {alerts.data && alerts.data.items.length > 0 && (
            <ul className="divide-y divide-slate-100">
              {alerts.data.items.map((alert) => (
                <li key={alert.alertId} className="flex flex-wrap items-center gap-3 px-4 py-3">
                  <span className="min-w-0 flex-1 truncate text-sm font-semibold">
                    <Ltr>{alert.alertType}</Ltr>
                  </span>
                  <RiskBadge level={alert.severity === 'Critical' ? 'Critical' : 'Warning'} />
                  <StatusBadge status={alert.status} />
                  <span className="text-xs text-slate-500">{formatDateTime(alert.openedAt)}</span>
                </li>
              ))}
            </ul>
          )}
        </Card>
      )}

      {tab === 'care' && (
        <Card>
          <CardHeader title="فريق الرعاية" />
          <div className="card-body flex flex-col gap-3 text-sm">
            <div>
              <p className="mb-1 font-semibold text-slate-700">الأطباء</p>
              <ul className="flex flex-col gap-1">
                {patient.careTeam.filter((member) => member.kind === 'Doctor').map((member) => (
                  <li key={member.assignmentId} className="flex items-center gap-2">
                    {member.fullName}
                    {member.isResponsible && (
                      <span className="rounded-full bg-primary-50 px-2 py-0.5 text-xs font-semibold text-primary-800">
                        طبيب مسؤول
                      </span>
                    )}
                  </li>
                ))}
              </ul>
            </div>
            <div>
              <p className="mb-1 font-semibold text-slate-700">مقدمو الرعاية</p>
              {patient.careTeam.filter((member) => member.kind === 'Caregiver').length === 0 ? (
                <p className="text-slate-500">لا يوجد</p>
              ) : (
                <ul className="flex flex-col gap-1">
                  {patient.careTeam.filter((member) => member.kind === 'Caregiver').map((member) => (
                    <li key={member.assignmentId} className="flex flex-wrap items-center gap-2">
                      {member.fullName}
                      <span className="text-xs text-slate-500">
                        {member.linkStatus === 'pending' ? 'بانتظار موافقة المريض' : 'مرتبط'}
                      </span>
                    </li>
                  ))}
                </ul>
              )}
            </div>
            <div>
              <p className="mb-1 font-semibold text-slate-700">جهات الاتصال في الطوارئ</p>
              <ul className="flex flex-col gap-1">
                {patient.emergencyContacts.map((contact) => (
                  <li key={contact.id}>
                    {contact.fullName} ({contact.relationship}) · <Ltr>{contact.phoneNumber}</Ltr>
                  </li>
                ))}
              </ul>
            </div>
          </div>
        </Card>
      )}

      {tab === 'devices' && (
        <Card>
          <CardHeader title="الأجهزة" />
          {patient.devices.length === 0 ? (
            <EmptyState />
          ) : (
            <ul className="divide-y divide-slate-100">
              {patient.devices.map((device) => (
                <li key={device.id} className="flex flex-wrap items-center gap-3 px-4 py-3 text-sm">
                  <Ltr>{device.serialNumber}</Ltr>
                  <span className="text-xs text-slate-500">{device.deviceType}</span>
                  <StatusBadge status={device.connectionStatus} />
                  <span className="ms-auto text-xs text-slate-500">{formatDateTime(device.lastSeenAt)}</span>
                </li>
              ))}
            </ul>
          )}
        </Card>
      )}
    </div>
  )
}
