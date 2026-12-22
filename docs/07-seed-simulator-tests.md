# 07 - Seed Data, Sensor Simulator, Tests

## Synthetic seed (Development only; idempotent; `dotnet run -- seed` or on startup in Development)
Accounts use `Seed:DemoPassword` from user-secrets (never hardcoded in git; README explains how to set it).
| Role | Count | Example (synthetic Egyptian names) |
|---|---|---|
| Doctor | 2 | د. هبة الشريف (cardiology), د. كريم منصور (internal medicine) |
| Patient | 8 | mix of ages 28-82; two have 2 doctors; one has no responsible doctor |
| Caregiver | 3 | linked to 1-2 patients; one link with consent PENDING (to demo "no access until consent"); one with CanReceiveCriticalAlerts = false |
| Devices | 8 patient devices `SIM-001..SIM-008` (type Simulator/Wearable) + 1 BloodPressureMonitor example | |
| Emergency contacts | 1-2 per patient | |
- Generate ~24h of historical measurements per patient (every 1-5 minutes, plausible values with smooth variation, a few gaps to simulate connectivity loss) via the same ingestion service so risk assessments and alerts are produced by the real code path. Total target ~30-60k MeasurementValues.
- Produce a few alerts in different states (Active Critical, Acknowledged Warning, Resolved, AutoClosed) so every UI screen has data on first launch.
- Emails like `doctor1@vitalink.demo`, `patient1@vitalink.demo`, `caregiver1@vitalink.demo` (fake domain). All data is fake; say so in README.

## Sensor simulator (`tools/Vitalink.Simulator`, C# .NET 9 console)
CLI examples:
```text
dotnet run --project tools/Vitalink.Simulator -- --api https://localhost:7254 --key <ingestion key> --device SIM-001 --scenario normal --interval 2
Scenarios: normal | drift-warning | critical-spike | flapping | offline-replay | duplicate-storm | bad-data
```
- Reads the ingestion key from `--key` or `VITALINK_INGESTION_KEY` env var (never hardcode).
- Each reading: new GUID `eventId`, incrementing `sequence`, `measuredAtUtc`, `source: "Simulator"`, realistic random walk around a baseline.
- `offline-replay`: simulate connectivity loss (calls fail), buffer readings in a local queue (JSON file), retry with exponential backoff + jitter using the SAME eventIds, then replay in order when the API returns; print a summary (sent, retried, duplicates acknowledged, failures).
- `duplicate-storm`: send the same event 5 times; expect 1x 201 and 4x 200.
- `bad-data`: send invalid payloads; expect 400/404/409/422 as documented.
- Console output is a compact table per second; exit codes non-zero on unexpected statuses so it can be used in a demo script.
- Optional flag `--multi N` runs N simulated devices concurrently.
- Because the AI is the primary alert trigger, demo scenarios should normally run with `--via-ai`. Historical seeding must also create alerts through the AI path or the fallback, never by inserting alerts directly.
- Flag `--via-ai <url>` (+ `--ai-key` or env `VITALINK_AI_INTAKE_KEY`) sends readings to the AI service `/ingest` instead of the backend (docs/09). Send >= 15 normal readings before a spike so window-based models can score.

## Risk rules (demo) - `RiskRules` in appsettings
- Config shape (example structure only; fill with generic conservative placeholders and mark unreviewed):
```json
"RiskRules": { "reviewStatus": "UNREVIEWED_DEMO", "rules": [
  { "code": "SPO2_LOW", "type": "SpO2", "warningBelow": null, "criticalBelow": null },
  { "code": "HEART_RATE_HIGH", "type": "HeartRate", "warningAbove": null, "criticalAbove": null } ] }
```
(the `null` values are intentionally blank in this document: the agent must put generic conservative demo values in the real config, keep `reviewStatus` as UNREVIEWED_DEMO, and list the values in docs/PROGRESS.md so the owner can have them reviewed by the supervisor/medical source). Also rules for low heart rate, high temperature, blood pressure (systolic/diastolic), glucose. The assessor returns findings + overall level + a short technical explanation. It must be unit-tested and replaceable by the AI endpoint without code changes elsewhere (interface `IRiskAssessor`).
- Expose read-only `GET /api/config/risk-rules` (authenticated) so the UI can show the active demo rules and the "unreviewed" flag; the frontend must not hardcode thresholds.

## Background services (Infrastructure)
- `DeviceConnectivityService`: every 15 s mark devices Offline if `LastSeenAt` older than `Devices:OfflineAfterSeconds`; a device that was Online and goes Offline creates (once) an alert type `DEVICE_OFFLINE` (Warning, recipients like Warning) only if it previously sent data; auto-closes when data resumes.
- `HardwareCommandExpiryService`: sets `Expired` for non-terminal commands past `ExpiresAt` (until MQTT exists).

## Test plan (xUnit; integration tests on `VitalinkDb_Test`, recreated per run; WebApplicationFactory)
Unit:
- RiskAssessor: normal/warning/critical, multiple findings, missing values (partial batch), BP pairs.
- AlertService: open on threshold, dedup (same type -> one alert, OccurrenceCount increments), escalation Warning -> Critical, auto-close after N normals, cooldown, re-analysis never opens alerts, recipients per severity.
- Unit conversion (F -> C, mmol/L -> mg/dL) and sanity-range rejection.
Integration (real SQL Server):
- Auth: login ok/fail; 401 without token; token role matches `Users.Role`.
- Access control: doctor A cannot read doctor B's patient (404); patient cannot read another patient; caregiver without consent gets 404; caregiver with consent read-only (write endpoints 403); caregiver cannot see MedicalHistory.
- Ingestion: 201 first, 200 identical duplicate, 409 mismatch, 400 invalid (duplicate type in batch, unknown type, NaN, out-of-range, bad unit), 404 unknown device, 422 unlinked device; concurrent duplicate requests produce exactly one row (race test).
- DB constraints: cannot insert second active assignment for same doctor+patient; cannot create Doctor user with PatientProfile; cannot link a measurement to a device of another patient; two open alerts same patient+type rejected; second RiskAssessment for same (measurement, source, version) rejected while different versions are allowed.
- Alerts: acknowledge/resolve transitions and permissions; ALREADY_RESOLVED; recipients snapshot.
- AI endpoint: idempotent retry; re-analysis stores without alerts; `qualityFlag` stores without alerts; wrong API key -> 401; AI warning opens ONE `AI_ANOMALY` alert and dedups; ingesting the measurement through the AI endpoint then again through `POST /api/measurements` yields one measurement; in `AiPrimary` a RuleBased-only reading opens no alert, AI-silence fallback opens one `RuleFallback` alert, `Mode=RulesPrimary` suppresses AI alerts.
- Hardware commands: created for Critical with device; expire correctly; invalid ack transitions rejected.
Report the final test counts (passed/failed/skipped) in docs/PROGRESS.md. Do not skip failing tests silently.
