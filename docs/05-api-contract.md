# 05 - API Contract

Base path `/api`. JSON camelCase. Auth: `Authorization: Bearer <jwt>` for users; `X-Api-Key` for machine endpoints (simulator/device = `Ingestion:ApiKey`, AI service = `Ai:ApiKey`). Machine keys work only on their own endpoints.
Every endpoint must appear in Swagger with request/response examples and the JWT "Authorize" button working.

## Error format (ProblemDetails + errorCode)
```json
{ "type": "about:blank", "title": "Validation failed", "status": 400, "errorCode": "VALIDATION_FAILED",
  "errors": { "values[0].value": ["must be a finite number"] }, "traceId": "..." }
```
Codes (frontend maps each to an Arabic message): `VALIDATION_FAILED, INVALID_CREDENTIALS, ACCESS_DENIED, NOT_FOUND, DUPLICATE_EVENT_PAYLOAD_MISMATCH, DEVICE_NOT_FOUND, DEVICE_NOT_LINKED, UNIT_NOT_SUPPORTED, VALUE_OUT_OF_SENSOR_RANGE, ALREADY_RESOLVED, INVALID_STATE_TRANSITION, CONSENT_REQUIRED, EMAIL_ALREADY_USED, DEVICE_HAS_HISTORY`.

## Access control matrix (enforced in `IPatientAccessService`, tested)
| Actor | Patient data access | Rule |
|---|---|---|
| Doctor | patients with an active DoctorPatientAssignment (EndedAt NULL) | write + read |
| Patient | only own record | read; limited writes (emergency contacts, consent) |
| Caregiver | patients with active link AND ConsentAt NOT NULL | read-only; no MedicalHistory/BaselineConditions |
Inaccessible patient id -> 404 `NOT_FOUND`. Wrong role for an endpoint -> 403 `ACCESS_DENIED`. Missing/invalid token -> 401.

## Auth
| Method | Route | Who | Notes |
|---|---|---|---|
| POST | /api/auth/login | anonymous | `{email,password}` -> 200 `{accessToken, expiresAtUtc, user:{id,fullName,email,role}}`; 401 `INVALID_CREDENTIALS` (same message for unknown email and wrong password); Identity lockout enabled |
| GET | /api/auth/me | any | current user + role (+ `patientId` for Patient) |
| POST | /api/auth/change-password | any | `{currentPassword,newPassword}` |

## Dashboard
| GET | /api/dashboard/summary | Doctor | `{ patientsCount, activeAlerts:{critical,warning}, devices:{online,offline,total}, patientsByRisk:{normal,warning,critical,unknown}, recentAlerts:[AlertListItem x5], lastMeasurementAt }` computed for the doctor's patients only |
|---|---|---|---|

## Patients
| Method | Route | Who | Notes |
|---|---|---|---|
| GET | /api/patients?search&riskLevel&hasOpenAlerts&page&pageSize | Doctor, Caregiver | list item: `{id, fullName, age, gender, latestRiskLevel, openAlertsCount, deviceStatus, lastMeasurementAt}`; Patient -> 403 (uses `/api/auth/me`) |
| GET | /api/patients/{id} | all (per matrix) | profile, devices, care team summary; MedicalHistory/BaselineConditions only for Doctor/Patient |
| POST | /api/patients | Doctor | creates User(Role=Patient)+PatientProfile+DoctorPatientAssignment(IsResponsible = true if no responsible doctor yet) in ONE transaction; returns 201 `{id, ..., temporaryPassword}` (shown once; prototype only) |
| PUT | /api/patients/{id} | Doctor | profile fields |
| PATCH | /api/patients/{id}/status | Doctor | `{isActive}` |
| GET/POST/PUT/DELETE | /api/patients/{id}/emergency-contacts[/{contactId}] | Doctor, Patient(self) | |
| GET | /api/patients/{id}/care-team | per matrix | doctors + caregivers with link status (pending consent / active / ended) |
| POST | /api/patients/{id}/doctors | Doctor (assigned) | `{doctorId,isResponsible}`; duplicate active assignment -> 409 |
| DELETE | /api/patients/{id}/doctors/{assignmentId} | Doctor (assigned) | sets EndedAt (history kept) |
| POST | /api/patients/{id}/caregivers | Doctor, Patient(self) | `{caregiverEmail, relationship, canReceiveCriticalAlerts}` -> assignment with ConsentAt NULL (no access yet) |
| POST | /api/caregiver-links/{assignmentId}/consent | Patient (the linked patient only) | sets ConsentAt (never the caregiver) |
| POST | /api/caregiver-links/{assignmentId}/revoke | Patient, Doctor | sets EndedAt |
| GET | /api/doctors | Doctor | for assignment pickers |

## Measurements
| Method | Route | Who | Notes |
|---|---|---|---|
| GET | /api/measurement-types | any authenticated | code, displayName, unit |
| GET | /api/patients/{id}/measurements?from&to&page&pageSize | per matrix | each item: `{measurementId, measuredAtUtc, source, values:[{type,value,unit}], riskLevel}` (latest assessment) |
| GET | /api/patients/{id}/measurements/latest | per matrix | latest value per type + measuredAt + latestRiskLevel |
| GET | /api/patients/{id}/series?types=HeartRate,SpO2&from&to&maxPoints=300 | per matrix | downsampled (bucket average computed in SQL/LINQ) `{type, unit, points:[{t,v}]}`; default range 24h |
| POST | /api/measurements | Ingestion key | see below |

### POST /api/measurements (idempotent ingestion)
```json
{ "eventId": "7b0c1d52-...", "deviceSerial": "SIM-001", "source": "Simulator", "sequence": 1042,
  "measuredAtUtc": "2026-12-04T09:15:03Z",
  "values": [ {"type":"HeartRate","value":85,"unit":"bpm"}, {"type":"SpO2","value":97,"unit":"%"},
              {"type":"SystolicBloodPressure","value":120,"unit":"mmHg"}, {"type":"DiastolicBloodPressure","value":80,"unit":"mmHg"} ] }
```
- Validation: eventId is a GUID; at least one value; no duplicate type in the batch; known type; unit supported/convertible; finite number; within sensor-sanity range; `measuredAtUtc` not more than 5 minutes in the future (config) and not older than 30 days.
- Device lookup by `deviceSerial` (404 `DEVICE_NOT_FOUND`); device must be linked to a patient (422 `DEVICE_NOT_LINKED`). PatientId is derived from the device, never trusted from the body.
- Flow (one DB transaction): store Measurement + Values -> update `Device.LastSeenAt` and `ConnectionStatus = Online` -> run `IRiskAssessor` (RuleBased) -> store RiskAssessment -> `AlertService.ProcessAssessment` -> commit.
- 201 `{ measurementId, eventId, duplicate:false, riskLevel, alertId|null }`; 200 `{..., duplicate:true}` if the same EventId and identical payload; 409 `DUPLICATE_EVENT_PAYLOAD_MISMATCH` if EventId reused with different content; 400/404/422 as above. Handle the race (SQL 2601/2627) as duplicate.

## AI assessments (for the team's Python service)
| POST | /api/ai/assessments | AI key | |
|---|---|---|---|
```json
{ "eventId": "7b0c1d52-...", "isReanalysis": false,
  "measurement": { "...same body as POST /api/measurements (required only if the event is not stored yet)..." },
  "assessment": { "modelVersion": "v1.0", "riskLevel": "Warning", "riskScore": 0.62, "confidenceScore": 0.81,
                  "explanation": "short technical text", "assessedAtUtc": "2026-12-04T09:15:04Z" } }
```
- Stores a RiskAssessment with `Source = AiModel`; idempotent on `(measurement, AiModel, modelVersion)` -> 200 on retry.
- If `isReanalysis = true`: store only, never touch alerts. Otherwise run the same `AlertService.ProcessAssessment`.
- Score meanings/ranges are defined by the AI owner; store as given. Do not claim accuracy.
- Optional `assessment.qualityFlag` (bool, default false): true = sensor/data-quality problem or model error -> store only, never open/update alerts. `modelVersion` is free text (e.g. `rpm-iforest@2026-12-20`). Full behavior, config switch and gates: docs/09.
- If `measurement` is supplied and the event is new, ingest it through the same pipeline as `POST /api/measurements` (including the built-in RuleBased assessment). If it already exists with an identical payload, only attach the assessment.

## Alerts
| Method | Route | Who | Notes |
|---|---|---|---|
| GET | /api/alerts?status&severity&patientId&from&to&page&pageSize | Doctor (all alerts of assigned patients), Patient (own), Caregiver (where recipient) | list item: `{alertId, patientId, patientName, alertType, severity, status, message, occurrenceCount, openedAt, lastSeenAt, acknowledgedByMe, isRead}` |
| GET | /api/alerts/unread-count | any | for the bell badge |
| GET | /api/alerts/{id} | per matrix | detail: recipients (name, role, notifiedAt/readAt/acknowledgedAt), trigger + last assessment, hardware commands |
| POST | /api/alerts/{id}/read | recipient | sets ReadAt |
| POST | /api/alerts/{id}/acknowledge | recipient or assigned Doctor | Active -> Acknowledged; own recipient row gets AcknowledgedAt |
| POST | /api/alerts/{id}/resolve | assigned Doctor | -> Resolved, ResolvedAt, ResolvedByUserId; queues CancelAlert command if a device command is active; 409 `ALREADY_RESOLVED` |
`Message` is generated by the system from the finding (e.g., `SPO2_LOW`); the UI renders its own Arabic text from `alertType` and never relies on this string.

## Devices and commands
| Method | Route | Who | Notes |
|---|---|---|---|
| GET | /api/devices?patientId | Doctor | own patients' devices |
| POST | /api/devices | Doctor | `{serialNumber, deviceType, model?, patientId?}` |
| PATCH | /api/devices/{id} | Doctor | edit / (un)assign; reassigning a device that has measurements for another patient -> 409 `DEVICE_HAS_HISTORY` |
| GET | /api/devices/{id}/commands | Doctor | command history |
| POST | /api/devices/commands/{commandId}/ack | Ingestion key | `{status: Received|Executed|Rejected, detail?}`; enforce valid transitions only (INVALID_STATE_TRANSITION) |

## Health
`GET /api/health` (anonymous, existing), `GET /api/health/ready` (checks DB). Remove the old temporary `/api/health/db`.

## Required status-code behavior tests (see docs/07)
401 without token; 403 wrong role; 404 inaccessible patient; 409 duplicate payload mismatch; 200 duplicate identical; 400 invalid values; consent-pending caregiver gets 404 on patient data.
