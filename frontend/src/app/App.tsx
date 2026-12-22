import { Navigate, Route, Routes } from 'react-router-dom'
import { useAuth } from './auth'
import { RequireAuth, RequireRole, homeFor } from './guards'
import { AppLayout } from './layouts/AppLayout'
import { LoginPage } from '../features/auth/LoginPage'
import { DashboardPage } from '../features/dashboard/DashboardPage'
import { PatientsPage } from '../features/patients/PatientsPage'
import { PatientCreatePage } from '../features/patients/PatientCreatePage'
import { PatientDetailPage } from '../features/patients/PatientDetailPage'
import { AlertsPage } from '../features/alerts/AlertsPage'
import { AlertDetailPage } from '../features/alerts/AlertDetailPage'
import { DevicesPage } from '../features/devices/DevicesPage'
import { ProfilePage } from '../features/profile/ProfilePage'
import { MyVitalsPage } from '../features/portal/MyVitalsPage'
import { MyHistoryPage } from '../features/portal/MyHistoryPage'
import { MyCareTeamPage } from '../features/portal/MyCareTeamPage'
import { CarePatientsPage } from '../features/care/CarePatientsPage'
import { CarePatientPage } from '../features/care/CarePatientPage'

function Home() {
  const { user } = useAuth()
  if (!user) return <Navigate to="/login" replace />
  return <Navigate to={homeFor(user.role)} replace />
}

function Shell({ children }: { children: React.ReactNode }) {
  return (
    <RequireAuth>
      <AppLayout>{children}</AppLayout>
    </RequireAuth>
  )
}

export default function App() {
  return (
    <Routes>
      <Route path="/login" element={<LoginPage />} />
      <Route path="/" element={<Shell><Home /></Shell>} />

      {/* Doctor */}
      <Route path="/dashboard" element={<Shell><RequireRole roles={['Doctor']}><DashboardPage /></RequireRole></Shell>} />
      <Route path="/patients" element={<Shell><RequireRole roles={['Doctor']}><PatientsPage /></RequireRole></Shell>} />
      <Route path="/patients/new" element={<Shell><RequireRole roles={['Doctor']}><PatientCreatePage /></RequireRole></Shell>} />
      <Route path="/patients/:id" element={<Shell><RequireRole roles={['Doctor']}><PatientDetailPage /></RequireRole></Shell>} />
      <Route path="/alerts" element={<Shell><RequireRole roles={['Doctor']}><AlertsPage /></RequireRole></Shell>} />
      <Route path="/alerts/:id" element={<Shell><RequireRole roles={['Doctor']}><AlertDetailPage /></RequireRole></Shell>} />
      <Route path="/devices" element={<Shell><RequireRole roles={['Doctor']}><DevicesPage /></RequireRole></Shell>} />

      {/* Patient portal */}
      <Route path="/me" element={<Shell><RequireRole roles={['Patient']}><MyVitalsPage /></RequireRole></Shell>} />
      <Route path="/me/history" element={<Shell><RequireRole roles={['Patient']}><MyHistoryPage /></RequireRole></Shell>} />
      <Route path="/me/alerts" element={<Shell><RequireRole roles={['Patient']}><AlertsPage scope="me" /></RequireRole></Shell>} />
      <Route path="/me/care-team" element={<Shell><RequireRole roles={['Patient']}><MyCareTeamPage /></RequireRole></Shell>} />

      {/* Caregiver portal */}
      <Route path="/care" element={<Shell><RequireRole roles={['Caregiver']}><CarePatientsPage /></RequireRole></Shell>} />
      <Route path="/care/patients/:id" element={<Shell><RequireRole roles={['Caregiver']}><CarePatientPage /></RequireRole></Shell>} />
      <Route path="/care/alerts" element={<Shell><RequireRole roles={['Caregiver']}><AlertsPage scope="me" /></RequireRole></Shell>} />

      <Route path="/profile" element={<Shell><ProfilePage /></Shell>} />
      <Route path="*" element={<Shell><NotFound /></Shell>} />
    </Routes>
  )
}

function NotFound() {
  return (
    <div className="card card-body text-center">
      <p className="text-lg font-bold text-slate-800">404</p>
      <p className="text-sm text-slate-600">الصفحة غير موجودة</p>
    </div>
  )
}
