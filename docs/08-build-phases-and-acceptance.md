# 08 - Build Phases, Gates, and Acceptance

Rule: a phase is complete only when its GATE commands were actually run and passed. Commit at the end of each phase and update docs/PROGRESS.md (status, files changed, commands run, results, deviations, assumptions, blockers, next phase).

## Phase 0 - Inspect and restructure
Do: read all docs; inspect the repo (`git status`, `git log`, csproj, Program.cs, appsettings); commit pending work (Swagger/SqlClient/health-db changes) first; create `Vitalink.sln` at repo root; `git mv Vitalink.Api src/Vitalink.Api`; delete the stray inner `.sln`; add `Vitalink.Domain`, `Vitalink.Application`, `Vitalink.Infrastructure`, `tests/Vitalink.Tests`; wire project references (docs/02); remove template leftovers; write `docs/PROGRESS.md`.
GATE: `dotnet build Vitalink.sln` OK; `dotnet run --project src/Vitalink.Api` -> `/api/health` 200 and `/swagger` loads; temporary `/api/health/db` still 200 against `localhost\SQL2022`.

## Phase 1 - Domain + EF Core + Identity + database
Do: entities/enums, DbContext, configurations, Identity (int keys), constraints/indexes per docs/03 and docs/erd, reference data (MeasurementTypes), `InitialCreate` migration, apply it to `VitalinkDb`, resolve the SqlClient compatibility check, replace `/api/health/db` with `/api/health/ready`.
GATE: `dotnet ef database update` OK; verify via `sqlcmd -S localhost\SQL2022 -E -d VitalinkDb` that all 15 tables, the filtered indexes, composite FKs and CHECK constraints exist (paste summary); `/api/health/ready` 200.

## Phase 2 - Auth and access control
Do: user-secrets setup instructions, JWT, login/me/change-password, role claim from `Users.Role`, authorization policies, `IPatientAccessService`, ProblemDetails middleware, Swagger "Authorize", seeding of accounts (demo password from secrets), tests for 401/403/404 matrix.
GATE: login works in Swagger for each role; access tests green.

## Phase 3 - Patients, care team, devices, emergency contacts
Do: all endpoints in docs/05 under Patients/Doctors/Devices (without measurements/alerts).
GATE: tests for creation transaction, assignment history/uniqueness, consent flow, caregiver restrictions green; Swagger walkthrough succeeds.

## Phase 4 - Measurements
Do: types endpoint, idempotent ingestion with validation/unit conversion, read endpoints (list, latest, series).
GATE: ingestion matrix tests green (201/200/409/400/404/422 + race); series query fast on seeded data (record timing).

## Phase 5 - Risk rules, alert engine, AI endpoint, hardware command records
Do: `RiskRules` config + `IRiskAssessor`, `AlertService` per docs/04, recipients, HardwareCommand creation/ack/expiry, `POST /api/ai/assessments`, alerts endpoints, risk-rules config endpoint.
GATE: alert unit + integration tests green; manual run with simulator `critical-spike` produces exactly one alert and one hardware command (Pending) and a repeated spike increments OccurrenceCount only.

## Phase 6 - Simulator, seed history, dashboard, background services
Do: `tools/Vitalink.Simulator`, historical seeding through the real pipeline, dashboard summary endpoint, DeviceConnectivityService, HardwareCommandExpiryService.
GATE: simulator scenarios behave as documented (including `offline-replay` and `duplicate-storm`); dashboard returns correct counts; services verified (device goes Offline then back Online).

## Phase 6b - AI service wiring (docs/09)
Do: copy the provided `ai-service/` as-is into the repo root; seed `RespiratoryRate` and `MeanArterialPressure`; extend `POST /api/ai/assessments` (ingest-if-new, qualityFlag, `AI_ANOMALY`), implement `AlertPolicy:Mode` (AiPrimary default) and the AI-silence fallback service; extend alert-detail DTO with assessment source/model/score/explanation; add simulator `--via-ai`; document the model swap in README.
GATE: the three gates in docs/09 (ai-service `pytest -q` = 31 passed; backend AI-endpoint tests green; end-to-end run with the API stopped for 30 s drains with no duplicates).

## Phase 7 - Frontend foundation
Do: Vite app, Tailwind RTL, Cairo font, i18n (ar), design tokens, UI primitives, API client, auth (login/guard/layout), doctor dashboard, patients list/create.
GATE: `npm run build`, `npm run lint` pass; login as doctor works end-to-end against the real API; RTL check at 360/768/1280 (screenshots in `docs/screenshots/`).

## Phase 8 - Frontend complete
Do: patient details (all tabs), alerts center + bell, devices page, patient portal, caregiver portal, profile, error-code mapping, empty/loading/error states, notice banner.
GATE: scripted end-to-end demo (docs section below) works with the simulator running; no mock data remains; Vitest tests green.

## Phase 9 - Hardening, documentation, defense material
Do: security review checklist (secrets, CORS, logging, error leakage, authz on every endpoint), README (setup in Arabic + English: prerequisites, user-secrets, migrations, run API/frontend/simulator, demo accounts), architecture diagram (Mermaid), ERD copies, API summary, known limitations, `docs/DEMO_SCRIPT.md`, `docs/DEFENSE_GUIDE.md`.
`docs/DEFENSE_GUIDE.md`: for each module (auth, access control, ERD, ingestion/idempotency, alert engine, risk rules, simulator, frontend RTL, testing) write: what it does, why this design, how it works in simple Egyptian Arabic (keep technical terms in English), and 5-8 likely professor questions with short model answers. Include honest limitations (prototype, demo thresholds, no real hardware/MQTT yet, no clinical validation).
GATE: fresh-clone test: follow the README from scratch in a clean folder (or document precisely what could not be verified); full test suite green; final report with commit list.

## Phase 10 - OPTIONAL: MQTT (only if the owner says "start phase 10")
Mosquitto + MQTTnet BackgroundService per docs/04, simulated ESP32 with acks, retry/expiry, duplicate-command handling tests.

## Phase 11 - OPTIONAL: Flutter patient/caregiver app (only if the owner asks)
Consumes the same REST API; not started otherwise.

## Demo scenario (must work at the end; write the final version in docs/DEMO_SCRIPT.md)
1. Doctor logs in -> dashboard shows patients and risk distribution.
2. Start simulator `normal` for 3 devices -> live values update on patient details and charts.
3. Run `critical-spike` for one patient -> one Critical alert appears (bell + alerts center) within seconds; caregiver (with consent) and patient also see it; a Pending hardware command is listed with the clear "not confirmed by device" status.
4. Repeat the spike -> same alert, OccurrenceCount increases (no duplicate alert).
5. Doctor acknowledges, then resolves -> statuses update everywhere.
5b. Run the simulator with `--via-ai` -> the alert detail shows both the rules and the AI assessment badges.
6. Run `offline-replay` -> readings buffered, API outage simulated, replay produces no duplicates; run `duplicate-storm` -> 1 created, 4 duplicates ignored.
7. Log in as caregiver with pending consent -> no patient data; patient grants consent -> access appears; unauthorized URL access shows the protected-access behavior.
8. Show Swagger, the ERD, and the test run summary.

## Final acceptance checklist
- [ ] `dotnet build` and `dotnet test` green; counts reported
- [ ] Frontend `npm run build` + lint + tests green
- [ ] Migrations reproduce the schema from scratch; constraints verified in SQL Server
- [ ] No secrets in git (`git grep` for keys/passwords); `appsettings.Example.json` present
- [ ] Every patient-scoped endpoint covered by access-control tests
- [ ] Arabic RTL verified on 360/768/1280; no hardcoded Arabic outside i18n
- [ ] Demo notice visible; no medical or accuracy claims
- [ ] AI placeholder clearly labelled (`stat-baseline`); model swap procedure documented in README; no AI accuracy claimed
- [ ] README, DEMO_SCRIPT, DEFENSE_GUIDE, PROGRESS (with deviations/assumptions/limitations) complete
