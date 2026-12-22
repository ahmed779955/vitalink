# 04 - Alert and MQTT Architecture (APPROVED)

## Ownership
- Python AI service: analyzes measurements, classifies risk, sends results to the Backend over HTTP. It does NOT create alerts and does NOT publish to MQTT.
- ASP.NET Core Backend: the single owner of alert orchestration. Validates input, verifies patient/device association, stores measurements + assessments, applies alert policy, creates/updates alerts, selects recipients, tracks acknowledgement/resolution, prevents duplicates, and is the only publisher of hardware commands.
- MQTT broker (Mosquitto): transport only.
- ESP32: collects sensors, publishes readings, executes authorized commands (LED + vibration), reports command status.
- Optional ESP32 local safety fallback: NOT implemented. Needs separate review/documentation/testing. Must never create backend alerts or replace backend alert management.

## Event workflow (target)
1. ESP32 -> MQTT measurement topic.  2. Python AI subscribes, analyzes.  3. AI -> Backend `POST /api/ai/assessments`.  4. Backend validates, verifies device-patient link.  5. Stores measurement + assessment.  6. Applies alert policy; creates/updates ONE alert.  7. Selects recipients.  8. If physical notification needed, creates a HardwareCommand and publishes it to MQTT.  9. ESP32 executes and acks.  10. Apps read alerts/status via backend APIs.

## What is built when
- Phases 1-9: HTTP ingestion (`POST /api/measurements`) from the C# simulator + a built-in rule-based assessor (`RiskAssessments.Source = RuleBased`) + alert engine + HardwareCommand records (no broker). The AI endpoint exists and works with a curl/Swagger call.
- Phase 10 (optional, only if the owner says so): MQTT with Mosquitto + MQTTnet `BackgroundService` and a simulated ESP32 that subscribes/acks.

## Alert policy (configurable in `AlertPolicy`; all values are defaults)
- Findings come from the assessor (e.g., `SPO2_LOW`, `HEART_RATE_HIGH`, `BP_HIGH`, `TEMPERATURE_HIGH`). `AlertType` = finding code. `RiskLevel` of an assessment = highest finding level.
- Open a new alert when `ConsecutiveReadingsToOpen` consecutive assessments (default: Critical=1, Warning=2) show the same finding.
- Deduplication: at most ONE open alert (Active or Acknowledged) per (PatientId, AlertType). New matching readings update it: `LastSeenAt`, `OccurrenceCount++`, `LastAssessmentId`.
- Escalation: Warning -> Critical on the same alert updates Severity and triggers the Critical notification rules once.
- Auto-close: after `AutoCloseAfterNormalReadings` (default 5) consecutive Normal readings, an open alert becomes `AutoClosed`.
- Cooldown: after Resolved/AutoClosed, do not reopen the same type for `CooldownMinutes` (default 5) unless severity is higher than before.
- Re-analysis of an old measurement with a new model version (`isReanalysis: true`) stores a new RiskAssessment and NEVER opens or updates alerts.
- `TriggerAssessmentId` = first assessment that opened the alert; `LastAssessmentId` = latest; both belong to the alert's patient (composite FK).

## Alerts from AI assessments (see docs/09)
- Findings from an `AiModel` assessment collapse into ONE code, `AI_ANOMALY` (AlertType). Same dedup/escalation/recipient rules apply.
- An unsupervised anomaly is "unusual", not "dangerous": the AI service sends Warning by default; Critical only if the model card sets an explicit reviewed score threshold.
- `qualityFlag = true` assessments (sensor artifact / model error) and `isReanalysis = true` never open or update alerts.
- OWNER DECISION: the AI is the primary alert trigger. `AlertPolicy:Mode` = `AiPrimary` (default) | `RulesPrimary` | `Both`; in AiPrimary the RuleBased assessment is informational, with a `RuleFallback` alert only if the AI is silent past `AlertPolicy:AiSilenceFallbackSeconds` (docs/09). Lifecycle, dedup and recipients stay owned by the backend.

## Recipient selection (decided by the backend only)
| Severity | Responsible doctor(s) | Other active doctors | Caregivers (active link + consent + CanReceiveCriticalAlerts) | Patient | Hardware (LED + vibration) |
|---|---|---|---|---|---|
| Warning | yes | no | no | yes (in app) | no |
| Critical | yes | fallback only if no responsible doctor | yes | yes | yes, if patient has a device |
- "Responsible doctor(s)" = active assignments with `IsResponsible = 1`.
- Recipients are stored in ALERT_RECIPIENTS at alert creation (snapshot); escalation adds missing recipients.
- First authorized recipient who acknowledges moves Alert.Status Active -> Acknowledged (each recipient keeps its own AcknowledgedAt).

## Hardware command lifecycle (no assumption that delivery proves execution)
`Pending -> Published -> DeviceReceived -> DeviceExecuted`; failures: `Rejected`, `Failed`, `Expired`, `DeviceOffline`.
- Create a command for each Critical alert (and a `CancelAlert` command when the alert is resolved/auto-closed) if the patient has a device.
- Payload (JSON, stored in `CommandPayload`):
```json
{ "schemaVersion": 1, "commandId": "guid", "alertId": "guid", "type": "ActivateAlert", "severity": "Critical",
  "issuedAtUtc": "2026-11-16T14:20:06Z", "expiresAtUtc": "2026-11-16T14:21:06Z",
  "actions": { "led": true, "vibration": true, "durationSec": 30 } }
```
- Without a broker (phases 1-9): commands stay `Pending`; a background service sets `Expired` after `ExpiresAt`. NEVER set `DeviceExecuted` except from a device ack. Simulator can ack through `POST /api/devices/commands/{commandId}/ack`.
- Duplicate-action guard: filtered unique index on (AlertId, DeviceId, CommandType) for non-terminal commands.
- Retry (MQTT phase): re-publish while `Pending/Published` and not expired, up to `MaxAttempts` (default 3), same `commandId`; the device ignores duplicates but re-sends its ack. After expiry -> `Failed` and the alert remains visible in apps.
- `DeviceExecuted` means the firmware activated the GPIO outputs; it does not prove the patient felt it. Document this limitation.

## MQTT design (Phase 10 only)
| Purpose | Topic | QoS | Retained |
|---|---|---|---|
| Measurements | `vitalink/v1/devices/{deviceSerial}/measurements` | 1 | no |
| Commands | `vitalink/v1/devices/{deviceSerial}/commands` | 1 | NO (a retained command would re-fire on reconnect) |
| Acks | `vitalink/v1/devices/{deviceSerial}/acks` | 1 | no |
| Status | `vitalink/v1/devices/{deviceSerial}/status` | 1 | yes, with Last Will |
- QoS 1 = at-least-once, so duplicates are expected: idempotency via `EventId` (measurements) and `commandId` (commands).
- Measurement payload: `{ schemaVersion, eventId, deviceSerial, sequence, measuredAtUtc, readings:[{type,value,unit}] }`. Ack payload: `{ schemaVersion, commandId, deviceSerial, status: Received|Executed|Rejected|Expired, reportedAtUtc, detail }`.
- Broker is local (Mosquitto, port 1883 dev; auth + TLS before any non-lab use).

## Idempotency summary
1. Measurements: unique `EventId`. Same EventId + same payload -> 200 (no side effects). Same EventId + different payload -> 409.
2. AI assessments: unique `(MeasurementId, Source, ModelVersion)`; retried POST -> 200.
3. Commands: `commandId` + the filtered unique index; device ignores duplicates.
4. Ingestion race: catch the unique-violation (SQL error 2601/2627) on EventId and treat it as a duplicate.
