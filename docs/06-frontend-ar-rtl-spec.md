# 06 - Frontend Spec (React + TypeScript + Vite + Tailwind, Arabic / RTL)

## Why this frontend
- A responsive web app is the fastest path to a demo professors can open on any laptop/phone on the local network, with one codebase and direct reuse of the API. React + TypeScript + Vite gives a fast dev loop and type-safe API models; Tailwind has logical utilities that make RTL correct by construction.
- A Flutter mobile app is NOT part of this build. If the owner later wants a native app for patients/caregivers, it consumes the same REST API (Phase 11, only when asked). The web app should be installable as a PWA only if time allows (COULD).

## Project setup (`frontend/`)
- `npm create vite@latest` (React + TS). Use current LTS Node; check `node -v`.
- Libs: react-router, @tanstack/react-query, axios, recharts, react-i18next + i18next, react-hook-form + zod, lucide-react, Radix UI primitives, `@fontsource/cairo`, Tailwind (current stable major, follow its Vite setup docs).
- Structure:
```text
frontend/src/
  app/            router, providers, layouts (AuthLayout, AppLayout)
  api/            axios client, typed endpoint functions, DTO types (mirror docs/05)
  features/       auth, dashboard, patients, alerts, devices, portal (patient), caregiver
  components/     ui primitives (Button, Card, Badge, Table, Tabs, Dialog, Toast, Skeleton, EmptyState, ErrorState, Spinner), charts, layout
  i18n/           ar.json (primary), en.json (stub, optional), index.ts
  lib/            format (dates/numbers), risk helpers, guards
```
- Vite dev proxy: `/api` -> `https://localhost:7254` with `secure:false`. `VITE_API_BASE_URL` optional override.
- Token storage: keep the access token in memory + `sessionStorage` (documented trade-off vs httpOnly cookies). Axios interceptor adds the Bearer header; on 401 clear session and redirect to login.

## RTL and Arabic rules (must follow)
- `index.html`: `<html lang="ar" dir="rtl">`. Set `document.dir` from the active language.
- Use Tailwind LOGICAL utilities only: `ms-*, me-*, ps-*, pe-*, start-*, end-*, text-start, text-end, border-s/e, rounded-s/e`. No `ml-/mr-/pl-/pr-/left-/right-` for layout. Icons that imply direction (arrows, chevrons) must flip in RTL (`rtl:-scale-x-100`).
- Font: Cairo (400/600/700). Base size 16px, line-height 1.7 for Arabic body text.
- Numbers: use Western digits (0-9) for all clinical values, IDs and charts to avoid ambiguity. Dates/times: `Intl.DateTimeFormat('ar-EG', { numberingSystem: 'latn', timeZone: 'Africa/Cairo' })`. Provide `formatDateTime`, `formatRelative` (e.g. "منذ 3 دقائق") in `lib/format.ts`.
- Units and medical symbols stay LTR inside RTL text: wrap in `<bdi dir="ltr">` or an `<Ltr>` component (e.g., `98 %`, `120/80 mmHg`, `SpO₂`).
- Charts: container `dir="ltr"` (time flows left to right, tooltips stay aligned) while all labels/titles are Arabic. Recharts needs explicit `isAnimationActive={false}` for large series.
- Tables: first column on the right automatically; numeric columns `text-end`; sortable headers with accessible labels.
- Forms: labels above inputs, validation messages in Arabic, `inputMode`/`dir="ltr"` on email, phone, serial number and password fields.
- i18n: every visible string via `t('...')`; keys namespaced (`common`, `auth`, `dashboard`, `patients`, `vitals`, `alerts`, `devices`, `errors`). Map every API `errorCode` to an Arabic message (`errors.<CODE>`). Medical terms: Arabic name + standard abbreviation where helpful.
- Vital sign labels (starter dictionary):
  HeartRate = نبضات القلب (HR) · SpO2 = تشبع الأكسجين (SpO₂) · Temperature = درجة الحرارة · SystolicBloodPressure = الضغط الانقباضي · DiastolicBloodPressure = الضغط الانبساطي · BloodGlucose = سكر الدم · PulseRate = معدل النبض
  Risk: Normal = طبيعي · Warning = تحذير · Critical = حرج · Unknown = غير متاح
  Alert status: Active = نشط · Acknowledged = تم الاستلام · Resolved = تمت المعالجة · Cancelled = ملغي · AutoClosed = أُغلق تلقائياً
  Roles: Doctor = طبيب · Patient = مريض · Caregiver = مرافق/مقدم رعاية
- Tone: simple professional Arabic (Modern Standard, readable). No slang in the UI.

## Design system
- Healthcare-professional, calm, high-contrast. Light theme first; dark mode is COULD.
- Tokens (CSS variables in Tailwind theme): primary teal/blue (e.g. teal-700), surface white/slate-50, text slate-900/600; semantic colors: Normal = green, Warning = amber, Critical = red, Unknown = slate. **Never rely on color alone**: every status uses color + icon + Arabic text.
- Cards radius 12px, soft border, minimal shadows; 8px spacing grid; max content width ~1280px; sidebar on the right (RTL) collapsing to a bottom/drawer nav on mobile.
- Accessibility: WCAG AA contrast, visible focus rings, keyboard navigable dialogs/tabs (Radix), `aria-live="polite"` for new alerts, tap targets >= 44px, charts have a text summary/table alternative.
- Always implement loading (Skeleton), empty (EmptyState with guidance), and error (ErrorState with retry) states.
- Permanent footer/notice component: "نظام تجريبي لأغراض أكاديمية - قواعد التنبيه تجريبية وغير معتمدة طبياً ولا تُغني عن التقييم الطبي." (the Arabic text may be refined; the notice must exist).

## Navigation and role-based layout
| Role | Routes |
|---|---|
| anonymous | `/login` |
| Doctor | `/` dashboard, `/patients`, `/patients/new`, `/patients/:id`, `/alerts`, `/alerts/:id`, `/devices`, `/profile` |
| Patient | `/me` (my vitals), `/me/history`, `/me/alerts`, `/me/care-team` (contacts, caregivers, consent requests), `/profile` |
| Caregiver | `/care` (linked patients), `/care/patients/:id` (read-only vitals/history/alerts), `/care/alerts`, `/profile` |
Route guards by role from `/api/auth/me`; unauthorized navigation redirects. Guards are UX only; the backend is the real enforcement.

## Screens
1. **Login**: email + password, error states (invalid credentials, network error), loading state, project name/logo, demo notice.
2. **Doctor dashboard**: KPI cards (patients, critical alerts, warnings, devices online/total), "patients needing attention" table sorted by risk then last alert, recent alerts list (acknowledge button), mini risk distribution chart. Auto-refresh every 5-10 s (react-query `refetchInterval`), pause when tab hidden.
3. **Patients list**: search, filter by risk level and "has open alerts", table with risk badge, device status dot, last measurement time (relative), open alerts count; pagination; "إضافة مريض" button -> form (name, email, phone, DOB, gender, medical history, baseline conditions); after creation show the one-time temporary password dialog with copy button and warning.
4. **Patient details** (tabs): 
   - Overview: header (name, age, gender, risk badge), latest-values cards (HR, SpO2, Temp, BP with timestamp and stale indicator if older than 5 min), mini trend sparklines, open alerts banner.
   - Trends: range selector (1h, 6h, 24h, 7d, custom), line charts per vital + BP combined (systolic/diastolic), tooltip with exact time/value, shaded region only if the backend returns configured demo reference ranges (do not hardcode thresholds in the frontend).
   - Measurements: table of raw batches (time, source, values, risk).
   - Alerts: patient's alerts with status filter.
   - Care team & contacts: doctors (responsible badge), caregivers (pending consent/active), emergency contacts CRUD; add doctor / link caregiver dialogs.
   - Devices: device list, status, last seen, command history.
   - MedicalHistory/BaselineConditions visible to Doctor/Patient only (hidden for Caregiver).
5. **Alerts center**: filters (status, severity, patient, date), list with severity/status badges, occurrence count, time; detail drawer: timeline (opened, escalated, acknowledged, resolved), recipients and their status, trigger/last assessment explanation, hardware command status (clearly "لم يتم التأكيد من الجهاز" when not executed), actions Acknowledge / Resolve (Doctor only for resolve). Bell icon with unread count in the header.
6. **Devices page** (Doctor): list/register/assign devices, online/offline.
7. **Patient portal** (`/me`): large, simple cards of own latest vitals with plain-language status, history charts, my alerts (acknowledge), emergency contacts, caregiver requests (consent/revoke) with explanatory text on what the caregiver will see.
8. **Caregiver portal** (`/care`): linked patients cards with risk badge, read-only patient view, alerts list with acknowledge.
9. **Profile**: name, email, change password, logout.
AI badges (docs/09): alert detail shows whether each assessment came from rules or from the AI model (badge + model version + parsed `evidence`); patient overview shows the latest AI risk level only when one exists. Never display fake AI output.
There is NO chatbot screen in this phase (do not add a fake one).

## Data layer rules
- One typed API module per feature; DTO types mirror docs/05; no `any`.
- react-query keys include role/patient/range; handle 401/403/404 consistently (404 on patient -> "غير موجود أو غير مصرح").
- Dates sent as UTC ISO; display in Africa/Cairo.
- No mock data in the final build. If mocks are used temporarily, they live in `src/mocks/` and are removed before the phase gate.

## Frontend quality gates
- `npm run build` and `npm run lint` pass; TypeScript strict.
- Manual RTL review of every screen at 360px, 768px, 1280px widths (take screenshots with Playwright if available and note any overflow/mirroring bugs).
- Basic component tests (Vitest + Testing Library) for: login form validation, role-based route guard, risk badge text/icon, date/number formatting helpers.
