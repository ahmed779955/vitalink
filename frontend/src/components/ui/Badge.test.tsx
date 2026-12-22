import { render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { RiskBadge, StatusBadge } from './Badge'

describe('RiskBadge', () => {
  it('shows Arabic text for every level', () => {
    const { rerender } = render(<RiskBadge level="Critical" />)
    expect(screen.getByText('حرج')).toBeInTheDocument()

    rerender(<RiskBadge level="Warning" />)
    expect(screen.getByText('تحذير')).toBeInTheDocument()

    rerender(<RiskBadge level="Normal" />)
    expect(screen.getByText('طبيعي')).toBeInTheDocument()
  })

  it('falls back to "غير متاح" when there is no level', () => {
    render(<RiskBadge level={null} />)
    expect(screen.getByText('غير متاح')).toBeInTheDocument()
  })
})

describe('StatusBadge', () => {
  it('renders the alert status', () => {
    render(<StatusBadge status="Acknowledged" />)
    expect(screen.getByText('Acknowledged')).toBeInTheDocument()
  })
})
