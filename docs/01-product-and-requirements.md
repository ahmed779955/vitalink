# 01 - Product and Requirements

## What VITALINK is
VITALINK | Intelligent Networked Patient Monitoring System (Benha University - Shoubra Faculty of Engineering, graduation project).
A remote patient monitoring system that collects patient vital signs (heart rate, SpO2, blood pressure, temperature, optionally blood glucose), transmits them reliably and securely, stores history, lets healthcare professionals monitor patients remotely, flags potentially abnormal measurements/patterns, notifies the right people, and (later) assists patients.

The official proposal's desired outcome (this is the primary reference):
- Collect and manage patient measurements; transmit them to the monitoring side.
- Remote visualization, historical review, trends over time.
- Identify potentially abnormal measurements/patterns; notify healthcare professionals; reduce false alerts without missing important events.
- Support multiple patients and multiple healthcare professionals.
- A patient-facing interface (assistance is optional/later).
- Demonstrate reliable and secure communication, including connectivity loss, duplicates, and recovery.
- Evaluate under different network conditions.

Technology (stack, protocols, AI model) was NOT fixed by the proposal; everything in docs/02 is a design decision, not an official requirement.

## Users and roles
| Role | Can do |
|---|---|
| Doctor | Sees only own (actively assigned) patients. Creates patients, edits patient data, manages devices, sees measurements/alerts, acknowledges and resolves alerts, manages care team links. |
| Patient | Own account. Sees own vitals, history, alerts, emergency contacts, care team. Grants/revokes caregiver consent. Acknowledges own alerts. |
| Caregiver | Own account, linked to one or more patients. Sees a linked patient ONLY if the link is active AND the patient consent exists. Receives critical alerts only if `CanReceiveCriticalAlerts`. Read-only on patient data. |

Rules: one role per user; a patient may have several doctors; doctors and caregivers never see unrelated patients.

## Scope tiers
MUST (demo-ready MVP):
1. Login (JWT) with roles; backend-enforced access control.
2. Patients: list/search/filter, details, create/edit (Doctor).
3. Devices registered per patient.
4. Measurement ingestion over HTTP from a sensor simulator, idempotent (EventId), with unit handling.
5. History + charts (heart rate, SpO2, temperature, blood pressure) with time-range selection; latest-values cards.
6. Rule-based risk assessment (demonstration rules) stored as RiskAssessments.
7. Alert engine: dedup (one open alert per patient+type), occurrence counting, escalation, recipients, lifecycle (Active/Acknowledged/Resolved/Cancelled/AutoClosed).
8. Alerts center (filters, acknowledge, resolve).
9. Doctor dashboard (summary + patients at risk + recent alerts).
10. Patient portal and Caregiver portal (read-focused).
11. Hardware command records and lifecycle (Pending -> Expired/Failed without MQTT; real publish/ack in the MQTT phase).
12. Connectivity-loss demo: simulator buffers readings offline and replays; duplicates are ignored.
13. Tests for access control, duplicates, invalid values, alert dedup.
14. Documentation: README, architecture, ERD, API, demo script, defense guide.

SHOULD:
- AI assessment endpoint (`POST /api/ai/assessments`) ready for the team's Python service (re-analysis with new model versions keeps old results).
- Device online/offline tracking.
- Emergency contacts management.

COULD (only after MUST/SHOULD are green):
- MQTT (Mosquitto + MQTTnet) hardware commands with device acks (docs/04).
- PWA install support for the web app.
- Dark mode.

OUT of scope unless the owner asks: chatbot, Flutter app, real sensors, SMS/email/push, cloud hosting, payments, multi-hospital tenancy.

## Non-functional requirements
- Runs fully on a local network / single dev machine (no paid cloud).
- Security: authentication, authorization on every patient-scoped endpoint, validation, safe errors, no secrets in git.
- Reliability: idempotent ingestion; retry-safe; handles connectivity loss.
- Privacy: minimum data exposure per role (e.g., caregivers do not see MedicalHistory).
- Performance target (prototype): dashboard and patient pages respond < 1s with ~10 patients and ~50k measurements.
- All timestamps stored UTC; UI shows Africa/Cairo time.

## Open decisions (do NOT invent; use the documented defaults)
| Item | Default used |
|---|---|
| Medical risk thresholds | Placeholder demo rules, flagged UNREVIEWED_DEMO; supervisor/medical source required later |
| ESP32 time source (NTP) | Unknown. Store both MeasuredAt (device time) and ReceivedAt (server time) |
| Python AI service owner | Unknown. Backend rule engine works alone; AI endpoint is ready |
| Blood pressure device model/protocol | Unknown. Model BP as separate values (systolic, diastolic, optional pulse) |
| IsResponsible | Multiple active doctors allowed; alert rules target "responsible doctor(s)" (IsResponsible = 1), falling back to all active doctors |
