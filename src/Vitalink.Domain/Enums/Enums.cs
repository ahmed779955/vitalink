namespace Vitalink.Domain.Enums;

// All enums are stored in the database as strings (HasConversion<string>) with CHECK constraints,
// so a row in SQL Server reads naturally and bad values are rejected at the database level too.

public enum Role { Doctor, Patient, Caregiver }
public enum Gender { Male, Female }
public enum MeasurementSource { Device, Simulator, Manual }
public enum AssessmentSource { RuleBased, AiModel }
public enum RiskLevel { Normal, Warning, Critical }
public enum AlertSeverity { Warning, Critical }
public enum AlertStatus { Active, Acknowledged, Resolved, Cancelled, AutoClosed }
public enum DeviceType { Wearable, BloodPressureMonitor, GlucoseMeter, Simulator }
public enum ConnectionStatus { Unknown, Online, Offline }
public enum HardwareCommandType { ActivateAlert, CancelAlert }
public enum HardwareCommandStatus { Pending, Published, DeviceReceived, DeviceExecuted, Rejected, Failed, Expired, DeviceOffline }
