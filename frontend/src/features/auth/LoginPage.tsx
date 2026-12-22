import { useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { z } from 'zod'
import { useTranslation } from 'react-i18next'
import { AuthLayout } from '../../app/layouts/AuthLayout'
import { useAuth } from '../../app/auth'
import { useErrorText } from '../../app/useErrorText'
import { homeFor } from '../../app/guards'
import { Button } from '../../components/ui/Button'

const schema = z.object({
  email: z.string().min(1, 'auth.emailRequired').email('auth.emailInvalid'),
  password: z.string().min(1, 'auth.passwordRequired'),
})

type FormValues = z.infer<typeof schema>

export function LoginPage() {
  const { t } = useTranslation()
  const { login } = useAuth()
  const navigate = useNavigate()
  const errorText = useErrorText()
  const [serverError, setServerError] = useState<string | null>(null)

  const {
    register,
    handleSubmit,
    formState: { errors, isSubmitting },
  } = useForm<FormValues>({ resolver: zodResolver(schema) })

  const onSubmit = handleSubmit(async (values) => {
    setServerError(null)
    try {
      const user = await login(values.email.trim(), values.password)
      navigate(homeFor(user.role), { replace: true })
    } catch (error) {
      setServerError(errorText(error))
    }
  })

  return (
    <AuthLayout>
      <form onSubmit={onSubmit} className="flex flex-col gap-4" noValidate>
        <h2 className="text-lg font-bold text-slate-900">{t('auth.loginTitle')}</h2>

        <div>
          <label className="label" htmlFor="email">
            {t('auth.email')}
          </label>
          <input
            id="email"
            type="email"
            dir="ltr"
            inputMode="email"
            autoComplete="username"
            className="field"
            aria-invalid={Boolean(errors.email)}
            {...register('email')}
          />
          {errors.email && <p className="mt-1 text-xs text-risk-critical">{t(errors.email.message ?? '')}</p>}
        </div>

        <div>
          <label className="label" htmlFor="password">
            {t('auth.password')}
          </label>
          <input
            id="password"
            type="password"
            dir="ltr"
            autoComplete="current-password"
            className="field"
            aria-invalid={Boolean(errors.password)}
            {...register('password')}
          />
          {errors.password && <p className="mt-1 text-xs text-risk-critical">{t(errors.password.message ?? '')}</p>}
        </div>

        {serverError && (
          <p className="rounded-lg bg-red-50 px-3 py-2 text-sm text-risk-critical" role="alert">
            {serverError}
          </p>
        )}

        <Button type="submit" disabled={isSubmitting}>
          {isSubmitting ? t('auth.submitting') : t('auth.submit')}
        </Button>
        <p className="text-center text-xs text-slate-500">{t('auth.demoNotice')}</p>
      </form>
    </AuthLayout>
  )
}
