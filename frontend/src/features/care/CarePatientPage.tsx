import { PatientDetailPage } from '../patients/PatientDetailPage'

/** Read-only view: same components as the doctor's page without the management tabs. */
export function CarePatientPage() {
  return <PatientDetailPage readOnly />
}
