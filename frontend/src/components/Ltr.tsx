import type { ReactNode } from 'react'

/** Medical values, units and IDs stay left-to-right inside the RTL layout. */
export function Ltr({ children }: { children: ReactNode }) {
  return (
    <bdi dir="ltr" className="inline-block tabular-nums">
      {children}
    </bdi>
  )
}
