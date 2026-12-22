import { render, screen } from '@testing-library/react'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { describe, expect, it } from 'vitest'
import { RequireAuth, homeFor } from './guards'
import { AuthProvider } from './auth'

describe('homeFor', () => {
  it('sends every role to its own landing page', () => {
    expect(homeFor('Doctor')).toBe('/')
    expect(homeFor('Patient')).toBe('/me')
    expect(homeFor('Caregiver')).toBe('/care')
  })
})

describe('RequireAuth', () => {
  it('redirects an anonymous visitor to the login page', () => {
    render(
      <MemoryRouter initialEntries={['/patients']}>
        <AuthProvider>
          <Routes>
            <Route path="/login" element={<p>login page</p>} />
            <Route
              path="/patients"
              element={
                <RequireAuth>
                  <p>patients page</p>
                </RequireAuth>
              }
            />
          </Routes>
        </AuthProvider>
      </MemoryRouter>,
    )
    expect(screen.getByText('login page')).toBeInTheDocument()
    expect(screen.queryByText('patients page')).not.toBeInTheDocument()
  })
})
