using Vitalink.Domain.Entities;
using Vitalink.Domain.Enums;

namespace Vitalink.Application.Alerts;

/// <summary>
/// The database face of the alert engine. Kept as ONE small interface so the engine itself
/// is pure, unit-testable logic (a fake store covers dedup/escalation/auto-close in tests).
/// </summary>
public interface IAlertStore
{
    Task<Alert?> GetOpenAlertAsync(int patientId, string alertType, CancellationToken ct);
    Task<Alert?> GetLastClosedAlertAsync(int patientId, string alertType, CancellationToken ct);

    /// <summary>Newest-first assessments relevant to alerting (mode-filtered, no reanalysis/quality flags).</summary>
    Task<List<RiskAssessment>> GetRecentAssessmentsAsync(int patientId, int count, AlertPolicyMode mode, CancellationToken ct);

    Task<List<Alert>> GetOpenAlertsAsync(int patientId, CancellationToken ct);
    Task<List<int>> ResolveRecipientUserIdsAsync(int patientId, AlertSeverity severity, CancellationToken ct);
    Task<List<Device>> GetPatientDevicesAsync(int patientId, CancellationToken ct);
    Task<bool> HasLiveCommandAsync(Guid alertId, int deviceId, HardwareCommandType type, CancellationToken ct);

    void AddAlert(Alert alert);
    void AddRecipient(AlertRecipient recipient);
    void AddHardwareCommand(HardwareCommand command);
    Task SaveChangesAsync(CancellationToken ct);
}
