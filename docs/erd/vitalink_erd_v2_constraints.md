# VitalLink ERD v2 - Constraints and Integrity Rules

Status: DESIGN ONLY. Nothing here has been executed against SQL Server yet.
It will be verified when the EF Core migration is created and applied.
All times are UTC. Enums are stored as nvarchar with CHECK constraints.

## 1. Role integrity (one role per user, matching profile)

| Rule | Mechanism |
|---|---|
| One role per user | `Users.Role` single column, CHECK IN (Doctor, Patient, Caregiver) |
| Role never changes | Backend rule + composite FK below blocks changing Role after profile exists |
| Profile must match role | `Users` UNIQUE (UserId, Role). Each profile table has `Role` column with CHECK (Role = 'Doctor' / 'Patient' / 'Caregiver') and FK (ProfileId, Role) -> Users (UserId, Role) |
| Password | Stored by ASP.NET Core Identity (PasswordHash is part of the Identity user table, not hand-rolled) |
| "Exactly one profile exists" | A FK cannot force a child row to exist. Backend creates User + Profile in ONE transaction |

## 2. Assignments

| Table | Constraint |
|---|---|
| DOCTOR_PATIENT_ASSIGNMENTS | Filtered UNIQUE (DoctorId, PatientId) WHERE EndedAt IS NULL; CHECK (EndedAt IS NULL OR EndedAt >= AssignedAt). Many doctors per patient allowed. History kept |
| DOCTOR_PATIENT_ASSIGNMENTS | IsResponsible: NO uniqueness enforced yet (pending decision, see section 8) |
| CAREGIVER_PATIENT_ASSIGNMENTS | Filtered UNIQUE (CaregiverId, PatientId) WHERE EndedAt IS NULL; CHECK (EndedAt IS NULL OR EndedAt >= ConsentAt) |
| CAREGIVER_PATIENT_ASSIGNMENTS | ConsentAt nullable. NULL = pending, no access |

Backend access rules (enforced in code, tested with unauthorized-access tests):
- Doctor sees a patient only with an active assignment (EndedAt IS NULL).
- Caregiver sees a patient only if EndedAt IS NULL AND ConsentAt IS NOT NULL.
- Caregiver receives critical alerts only if additionally CanReceiveCriticalAlerts = 1.
- Consent is granted by the patient, never by the caregiver.

## 3. Composite foreign keys (same-patient integrity)

Each referenced table gets a UNIQUE constraint including PatientId so children can prove they belong to the same patient.

| Child | Composite FK | Parent UNIQUE |
|---|---|---|
| MEASUREMENTS | (DeviceId, PatientId) -> DEVICES | DEVICES (DeviceId, PatientId) |
| RISK_ASSESSMENTS | (MeasurementId, PatientId) -> MEASUREMENTS | MEASUREMENTS (MeasurementId, PatientId) |
| ALERTS.TriggerAssessmentId | (TriggerAssessmentId, PatientId) -> RISK_ASSESSMENTS | RISK_ASSESSMENTS (AssessmentId, PatientId) |
| ALERTS.LastAssessmentId | (LastAssessmentId, PatientId) -> RISK_ASSESSMENTS | same |
| HARDWARE_COMMANDS | (DeviceId, PatientId) -> DEVICES | DEVICES (DeviceId, PatientId) |
| HARDWARE_COMMANDS | (AlertId, PatientId) -> ALERTS | ALERTS (AlertId, PatientId) |

Notes:
- Where a column is NULL (manual measurement without device, alert without assessment, command without alert) SQL Server skips the composite FK check.
- Plain FKs on PatientId -> PATIENT_PROFILES stay as well.
- Limitation: a device that already has measurements cannot be moved to another patient (the FK blocks it). Acceptable for the prototype. If needed later, add a DEVICE_ASSIGNMENTS history table.

## 4. Unique and filtered indexes

| Table | Index | Purpose |
|---|---|---|
| MEASUREMENTS | UNIQUE (EventId) | Duplicate event prevention (idempotency) |
| MEASUREMENTS | (PatientId, MeasuredAt DESC) | Charts / history queries |
| MEASUREMENTS | (DeviceId, MeasuredAt) | Device history, gap detection with Sequence |
| MEASUREMENT_TYPES | UNIQUE (Code) | HeartRate, SpO2, Temperature, SystolicPressure, DiastolicPressure, PulseRate, ... |
| MEASUREMENT_VALUES | UNIQUE (MeasurementId, MeasurementTypeId) | No duplicate type inside one batch |
| RISK_ASSESSMENTS | NO unique on MeasurementId alone | Multiple analyses / model versions kept |
| RISK_ASSESSMENTS | UNIQUE (MeasurementId, Source, ModelVersion) PROPOSED | Blocks duplicate rows from a retried POST of the same version. Needs your confirmation |
| ALERTS | Filtered UNIQUE (PatientId, AlertType) WHERE Status is open | One open alert per patient and type. Exact predicate verified at migration time |
| ALERT_RECIPIENTS | UNIQUE (AlertId, UserId) | One row per recipient |
| HARDWARE_COMMANDS | Filtered UNIQUE (AlertId, DeviceId, CommandType) WHERE Status is Pending/Published/DeviceReceived | No duplicate hardware action for the same alert |
| DEVICES | UNIQUE (SerialNumber) | Same value used as {deviceId} in MQTT topics |

## 5. CHECK constraints

- Users.Role, Measurements.Source (Device, Simulator, Manual), RiskLevel (Normal, Warning, Critical), Alert.Severity / Status, HardwareCommand.Status / CommandType, Device.DeviceType / ConnectionStatus: allowed values only.
- ALERTS: OccurrenceCount >= 1; ResolvedAt IS NULL OR ResolvedAt >= OpenedAt.
- HARDWARE_COMMANDS: ExpiresAt > CreatedAt; AttemptCount >= 0; ISJSON(CommandPayload) = 1.
- MEASUREMENT_TYPES: MinPlausibleValue <= MaxPlausibleValue when both set.

## 6. Delete behavior

- Default: NO ACTION (restrict). Health data is never silently cascaded. Users and patients are deactivated (IsActive), not deleted.
- Exception: MEASUREMENT_VALUES -> MEASUREMENTS may CASCADE (values belong to their batch).

## 7. Enforced in backend (cannot be a DB constraint)

- A Measurement must contain at least one value.
- Values are normalised to the canonical unit of their MeasurementType at ingest (e.g. glucose mg/dL vs mmol/L, Celsius vs Fahrenheit). The original unit is not stored.
- Plausibility ranges reject impossible sensor values. They are NOT medical thresholds.
- Re-analysis of an old Measurement with a new model version does NOT open new alerts. Only assessments of live incoming data can.
- Alert recipients are chosen by the backend from active assignments and consent, never by the AI service.
- Sequence is not unique (device counter resets on reboot). Used only with DeviceId for ordering and gap detection.
- ReceivedAt = server time. MeasuredAt = device time. If the ESP32 has no trusted clock (NTP undecided), the backend must decide how to handle it.

## 8. Open decisions

1. IsResponsible: at most ONE active responsible doctor per patient (recommended, needed by the "responsible doctor" alert rule) or several?
2. Confirm UNIQUE (MeasurementId, Source, ModelVersion) on RISK_ASSESSMENTS.
3. Identity vs manual authentication (this ERD assumes Identity).
4. Meaning and range of RiskScore and ConfidenceScore: to be defined by whoever owns the AI model. No range assumed.
5. Plausibility values per MeasurementType: need a reviewed source before seeding.
6. ESP32 time source (NTP).
