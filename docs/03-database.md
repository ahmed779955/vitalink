# 03 - Database (ERD v2 - APPROVED)

Files: `docs/erd/vitalink_erd_v2.mmd` (source), `.png`, `.pdf`, and `docs/erd/vitalink_erd_v2_constraints.md` (all constraints, indexes, backend-enforced rules, open decisions). Implement them exactly. 15 tables:
USERS, DOCTOR_PROFILES, PATIENT_PROFILES, CAREGIVER_PROFILES, EMERGENCY_CONTACTS, DOCTOR_PATIENT_ASSIGNMENTS, CAREGIVER_PATIENT_ASSIGNMENTS, DEVICES, MEASUREMENT_TYPES, MEASUREMENTS, MEASUREMENT_VALUES, RISK_ASSESSMENTS, ALERTS, ALERT_RECIPIENTS, HARDWARE_COMMANDS.

## EF Core / Identity mapping notes
- `ApplicationUser : IdentityUser<int>` mapped to table `Users`, with extra columns `FullName`, `Role` (string, CHECK IN Doctor/Patient/Caregiver), `IsActive`, `CreatedAt`. `Email` unique (normalized). `PhoneNumber` comes from IdentityUser.
- DbContext: `IdentityUserContext<ApplicationUser,int>` (users + claims/logins/tokens; no role tables). Put the role into the JWT as a `role` claim from `Users.Role`.
- Role/profile integrity: alternate key `(Id, Role)` on Users; each profile table has PK `Id` (= UserId, shared key), a `Role` column with a CHECK equal to its role (and a default value), and a composite FK `(Id, Role)` -> `Users(Id, Role)`. A user cannot change Role after a profile exists. User + profile are created in one transaction.
- Composite FKs for same-patient integrity (see constraints file section 3): add `UNIQUE (DeviceId, PatientId)` on Devices, `UNIQUE (MeasurementId, PatientId)` on Measurements, `UNIQUE (AssessmentId, PatientId)` on RiskAssessments, `UNIQUE (AlertId, PatientId)` on Alerts, then the composite FKs. SQL Server skips composite FK checks when a nullable member is NULL (that is intended).
- Filtered unique indexes (use `HasFilter`, verify the generated SQL in the migration):
  - Alerts: `(PatientId, AlertType)` WHERE `Status IN ('Active','Acknowledged')`.
  - DoctorPatientAssignments: `(DoctorId, PatientId)` WHERE `EndedAt IS NULL`.
  - CaregiverPatientAssignments: `(CaregiverId, PatientId)` WHERE `EndedAt IS NULL`.
  - HardwareCommands: `(AlertId, DeviceId, CommandType)` WHERE `Status IN ('Pending','Published','DeviceReceived')` AND `AlertId IS NOT NULL`.
- Other uniques: Measurements.EventId, MeasurementTypes.Code, MeasurementValues `(MeasurementId, MeasurementTypeId)`, AlertRecipients `(AlertId, UserId)`, Devices.SerialNumber, RiskAssessments `(MeasurementId, Source, ModelVersion)`.
- Delete behavior: NO ACTION everywhere except MeasurementValues -> Measurements (CASCADE). Never hard-delete users/patients; deactivate with `IsActive`.
- `RiskAssessments.Explanation` is `nvarchar(max)` (short text or JSON produced by the AI service).
- Types: `decimal(10,3)` for Value, `decimal(6,4)` for scores (RiskScore/ConfidenceScore are nullable, range not assumed), `nvarchar` with sensible max lengths, `CommandPayload nvarchar(max)` with `CHECK (ISJSON(CommandPayload) = 1)`.
- Guid keys: Alerts.AlertId and HardwareCommands.CommandId (generated in code). `bigint` identity for Measurements/MeasurementValues/RiskAssessments.
- Indexes for reads: Measurements `(PatientId, MeasuredAt DESC)`, `(DeviceId, MeasuredAt)`; Alerts `(PatientId, Status, OpenedAt DESC)`; AlertRecipients `(UserId, AlertId)`.
- Migration name for the first schema: `InitialCreate`. After applying, VERIFY in SQL Server (query `sys.tables`, `sys.foreign_keys`, `sys.indexes` with `has_filter`, `sys.check_constraints`) and paste a short summary in docs/PROGRESS.md.

## Reference data seeded by migration (MeasurementTypes)
Canonical units; names are stored in English, the UI translates by `Code` via i18n.
| Code | DisplayName | Unit | Sensor sanity range (technical, NOT medical) |
|---|---|---|---|
| HeartRate | Heart rate | bpm | 0 - 300 |
| SpO2 | Blood oxygen saturation | % | 0 - 100 |
| Temperature | Body temperature | C | 20 - 45 |
| SystolicBloodPressure | Systolic blood pressure | mmHg | 0 - 350 |
| DiastolicBloodPressure | Diastolic blood pressure | mmHg | 0 - 250 |
| PulseRate | Pulse rate (from BP device) | bpm | 0 - 300 |
| BloodGlucose | Blood glucose | mg/dL | 0 - 1000 |
| RespiratoryRate | Respiratory rate (optional; used by some models) | breaths/min | 0 - 100 |
| MeanArterialPressure | Mean arterial pressure (optional) | mmHg | 0 - 300 |

Min/Max here are only sensor-sanity limits to reject impossible readings; label them as such in a code comment. They are not clinical thresholds.

## Unit conversion (ingestion)
Values are normalized to the canonical unit before storage; the original unit is not stored. Support: Temperature `F` -> `C`; BloodGlucose `mmol/L` -> `mg/dL` (x 18.016). Any other unit mismatch -> 400 `UNIT_NOT_SUPPORTED`.

## Enumerations (strings)
- Role: Doctor, Patient, Caregiver
- Measurement.Source: Device, Simulator, Manual
- RiskAssessment.Source: RuleBased, AiModel
- RiskLevel: Normal, Warning, Critical
- Alert.Severity: Warning, Critical
- Alert.Status: Active, Acknowledged, Resolved, Cancelled, AutoClosed
- Device.DeviceType: Wearable, BloodPressureMonitor, GlucoseMeter, Simulator
- Device.ConnectionStatus: Unknown, Online, Offline
- HardwareCommand.CommandType: ActivateAlert, CancelAlert
- HardwareCommand.Status: Pending, Published, DeviceReceived, DeviceExecuted, Rejected, Failed, Expired, DeviceOffline
- Gender: Male, Female
