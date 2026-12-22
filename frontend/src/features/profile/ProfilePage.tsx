import { useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { z } from 'zod'
import { useTranslation } from 'react-i18next'
import { authApi } from '../../api/endpoints'
import { useAuth } from '../../app/auth'
import { useErrorText } from '../../app/useErrorText'
import { Card, CardHeader } from '../../components/ui/Card'
import { Button } from '../../components/ui/Button'

const schema = z.object({
  currentPassword: z.string().min(1, 'كلمة المرور الحالية مطلوبة'),
  newPassword: z.string().min(8, 'كلمة المرور الجديدة 8 أحرف على الأقل'),
})

type FormValues = z.infer<typeof schema>

export function ProfilePage() {
  const { t } = useTranslation()
  const { user, logout } = useAuth()
  const errorText = useErrorText()
  const navigate = useNavigate()
  const [message, setMessage] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)

  const {
    register,
    handleSubmit,
    reset,
    formState: { errors, isSubmitting },
  } = useForm<FormValues>({ resolver: zodResolver(schema) })

  const onSubmit = handleSubmit(async (values) => {
    setMessage(null)
    setError(null)
    try {
      await authApi.changePassword(values.currentPassword, values.newPassword)
      setMessage('تم تغيير كلمة المرور. سجّل الدخول من جديد.')
      reset()
    } catch (caught) {
      setError(errorText(caught))
    }
  })

  return (
    <div className="flex flex-col gap-4">
      <h1 className="text-xl font-bold text-slate-900">{t('nav.profile')}</h1>
      <Card>
        <CardHeader title={t('nav.profile')} />
        <div className="card-body flex flex-col gap-1 text-sm">
          <p><span className="font-semibold">{user?.fullName}</span></p>
          <p className="text-slate-600" dir="ltr">{user?.email}</p>
          <p className="text-slate-600">{user ? t(`roles.${user.role}`) : ''}</p>
        </div>
      </Card>

      <Card>
        <CardHeader title="تغيير كلمة المرور" />
        <form className="card-body flex flex-col gap-3" onSubmit={onSubmit} noValidate>
          <div>
            <label className="label" htmlFor="currentPassword">كلمة المرور الحالية</label>
            <input id="currentPassword" type="password" dir="ltr" className="field" {...register('currentPassword')} />
            {errors.currentPassword && <p className="mt-1 text-xs text-risk-critical">{errors.currentPassword.message}</p>}
          </div>
          <div>
            <label className="label" htmlFor="newPassword">كلمة المرور الجديدة</label>
            <input id="newPassword" type="password" dir="ltr" className="field" {...register('newPassword')} />
            {errors.newPassword && <p className="mt-1 text-xs text-risk-critical">{errors.newPassword.message}</p>}
          </div>
          {message && <p className="rounded-lg bg-green-50 px-3 py-2 text-sm text-risk-normal">{message}</p>}
          {error && <p className="rounded-lg bg-red-50 px-3 py-2 text-sm text-risk-critical">{error}</p>}
          <div className="flex justify-between">
            <Button type="submit" disabled={isSubmitting}>{t('common.save')}</Button>
            <Button
              type="button"
              variant="secondary"
              onClick={() => {
                logout()
                navigate('/login')
              }}
            >
              {t('common.logout')}
            </Button>
          </div>
        </form>
      </Card>
    </div>
  )
}
