import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { useTranslation } from 'react-i18next'
import { patientsApi } from '../../api/endpoints'
import { useAuth } from '../../app/auth'
import { useErrorText } from '../../app/useErrorText'
import { Card, CardHeader } from '../../components/ui/Card'
import { EmptyState, ErrorState, Skeleton } from '../../components/ui/States'
import { Ltr } from '../../components/Ltr'
import { formatDateTime } from '../../lib/format'
import { TrendChart } from '../patients/TrendChart'

const RANGES = [
  { key: '1h', hours: 1, label: 'ساعة' },
  { key: '6h', hours: 6, label: '6 ساعات' },
  { key: '24h', hours: 24, label: '24 ساعة' },
  { key: '7d', hours: 168, label: '7 أيام' },
] as const

export function MyHistoryPage() {
  const { t } = useTranslation()
  const { user } = useAuth()
  const errorText = useErrorText()
  const patientId = user?.id ?? 0
  const [range, setRange] = useState<(typeof RANGES)[number]['key']>('24h')

  const hours = RANGES.find((item) => item.key === range)?.hours ?? 24
  const from = new Date(Date.now() - hours * 3600_000).toISOString()

  const series = useQuery({
    queryKey: ['me', 'series', range],
    queryFn: () => patientsApi.series(patientId, { from, maxPoints: 200 }),
    enabled: patientId > 0,
  })
  const measurements = useQuery({
    queryKey: ['me', 'measurements', range],
    queryFn: () => patientsApi.measurements(patientId, { from, pageSize: 30 }),
    enabled: patientId > 0,
  })

  return (
    <div className="flex flex-col gap-4">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h1 className="text-xl font-bold text-slate-900">{t('nav.myVitals')}</h1>
        <div className="flex gap-1">
          {RANGES.map((item) => (
            <button
              key={item.key}
              onClick={() => setRange(item.key)}
              className={`min-h-9 rounded-lg px-3 text-sm font-semibold ${
                range === item.key ? 'bg-primary-700 text-white' : 'border border-slate-300 bg-white text-slate-700'
              }`}
            >
              {item.label}
            </button>
          ))}
        </div>
      </div>

      {series.isLoading ? (
        <Skeleton className="h-56" />
      ) : series.isError ? (
        <ErrorState message={errorText(series.error)} onRetry={() => void series.refetch()} />
      ) : (
        <TrendChart series={series.data} title="تطور المؤشرات" />
      )}

      <Card>
        <CardHeader title="آخر القراءات" />
        {measurements.data && measurements.data.items.length === 0 && <EmptyState />}
        {measurements.data && measurements.data.items.length > 0 && (
          <div className="overflow-x-auto">
            <table className="table-base">
              <thead>
                <tr>
                  <th>الوقت</th>
                  <th>القيم</th>
                </tr>
              </thead>
              <tbody>
                {measurements.data.items.map((item) => (
                  <tr key={item.measurementId}>
                    <td className="whitespace-nowrap text-xs">{formatDateTime(item.measuredAtUtc)}</td>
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
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Card>
    </div>
  )
}
