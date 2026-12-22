import { useTranslation } from 'react-i18next'
import { CartesianGrid, Line, LineChart, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts'
import type { Series } from '../../api/types'
import { Card, CardHeader } from '../../components/ui/Card'
import { EmptyState } from '../../components/ui/States'
import { formatTime } from '../../lib/format'

/** Charts are LTR (time flows left to right) while every label stays Arabic. */
export function TrendChart({ series, title }: { series?: Series[]; title: string }) {
  const { t } = useTranslation()
  const withPoints = (series ?? []).filter((s) => s.points.length > 0)
  if (withPoints.length === 0) return <EmptyState />

  return (
    <Card>
      <CardHeader title={title} />
      <div className="card-body flex flex-col gap-6">
        {withPoints.map((item) => (
          <figure key={item.type} className="flex flex-col gap-1">
            <figcaption className="text-sm font-semibold text-slate-700">
              {t(`vitals.${item.type}`, item.type)} <span className="text-xs text-slate-500">({item.unit})</span>
            </figcaption>
            <div dir="ltr" className="h-56 w-full">
              <ResponsiveContainer width="100%" height="100%">
                <LineChart data={item.points.map((point) => ({ t: point.t, v: point.v }))}>
                  <CartesianGrid strokeDasharray="3 3" stroke="#e2e8f0" />
                  <XAxis dataKey="t" tickFormatter={(value: string) => formatTime(value)} minTickGap={32} tick={{ fontSize: 11 }} />
                  <YAxis width={44} tick={{ fontSize: 11 }} domain={['auto', 'auto']} />
                  <Tooltip
                    labelFormatter={(value) => formatTime(String(value))}
                    formatter={(value) => [`${value} ${item.unit}`, t(`vitals.${item.type}`, item.type)]}
                  />
                  <Line type="monotone" dataKey="v" stroke="#0c6c67" strokeWidth={2} dot={false} isAnimationActive={false} />
                </LineChart>
              </ResponsiveContainer>
            </div>
          </figure>
        ))}
      </div>
    </Card>
  )
}
