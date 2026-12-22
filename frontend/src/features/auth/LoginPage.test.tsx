import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router-dom'
import { describe, expect, it } from 'vitest'
import { AuthProvider } from '../../app/auth'
import { LoginPage } from './LoginPage'

function renderLogin() {
  return render(
    <MemoryRouter>
      <AuthProvider>
        <LoginPage />
      </AuthProvider>
    </MemoryRouter>,
  )
}

describe('LoginPage', () => {
  it('shows the Arabic form labels', () => {
    renderLogin()
    expect(screen.getByLabelText('البريد الإلكتروني')).toBeInTheDocument()
    expect(screen.getByLabelText('كلمة المرور')).toBeInTheDocument()
  })

  it('validates an empty form without calling the API', async () => {
    renderLogin()
    await userEvent.click(screen.getByRole('button', { name: 'دخول' }))
    await waitFor(() => {
      expect(screen.getByText('البريد الإلكتروني مطلوب')).toBeInTheDocument()
      expect(screen.getByText('كلمة المرور مطلوبة')).toBeInTheDocument()
    })
  })

  it('rejects a malformed email', async () => {
    renderLogin()
    await userEvent.type(screen.getByLabelText('البريد الإلكتروني'), 'not-an-email')
    await userEvent.type(screen.getByLabelText('كلمة المرور'), 'secret123')
    await userEvent.click(screen.getByRole('button', { name: 'دخول' }))
    await waitFor(() => expect(screen.getByText('صيغة البريد الإلكتروني غير صحيحة')).toBeInTheDocument())
  })
})
