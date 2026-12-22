namespace Vitalink.Application.Alerts;

/// <summary>Alert read models (docs/05). Message is English system text; the UI renders Arabic from AlertType.</summary>
public record AlertListItemDto(
    Guid AlertId, int PatientId, string PatientName, string AlertType, string Severity, string Status,
    string Message, int OccurrenceCount, DateTime OpenedAt, DateTime LastSeenAt,
    bool AcknowledgedByMe, bool IsRead);

public record AlertRecipientDto(
    int UserId, string FullName, string Role, DateTime NotifiedAt, DateTime? ReadAt, DateTime? AcknowledgedAt);

/// <summary>One assessment attached to an alert. The UI shows whether it came from the rules or the AI model.</summary>
public record AlertAssessmentDto(
    long AssessmentId, string Source, string ModelVersion, string RiskLevel,
    decimal? RiskScore, decimal? ConfidenceScore, string? Explanation,
    bool QualityFlag, bool IsReanalysis, DateTime AssessedAt);

public record AlertCommandDto(
    Guid CommandId, int DeviceId, string CommandType, string Status,
    DateTime CreatedAt, DateTime ExpiresAt, DateTime? CompletedAt, string? StatusDetail);

public record AlertDetailDto(
    Guid AlertId, int PatientId, string PatientName, string AlertType, string Severity, string Status,
    string Message, string TriggerKind, int OccurrenceCount, DateTime OpenedAt, DateTime LastSeenAt,
    DateTime? ResolvedAt, int? ResolvedByUserId,
    AlertAssessmentDto? TriggerAssessment, AlertAssessmentDto? LastAssessment,
    IReadOnlyList<AlertRecipientDto> Recipients, IReadOnlyList<AlertCommandDto> HardwareCommands,
    bool AcknowledgedByMe, bool IsRead);

public record AlertListFilter(
    string? Status = null, string? Severity = null, int? PatientId = null,
    DateTime? From = null, DateTime? To = null, int Page = 1, int PageSize = 20);

public record UnreadCountDto(int UnreadCount, int OpenCount);
