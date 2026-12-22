using Vitalink.Application.Alerts;

namespace Vitalink.Application.Dashboard;

/// <summary>Doctor dashboard numbers (docs/05), computed only over the doctor's own patients.</summary>
public record DashboardCountsDto(int Critical, int Warning);

public record DashboardDevicesDto(int Online, int Offline, int Total);

public record DashboardRiskDto(int Normal, int Warning, int Critical, int Unknown);

public record DashboardSummaryDto(
    int PatientsCount,
    DashboardCountsDto ActiveAlerts,
    DashboardDevicesDto Devices,
    DashboardRiskDto PatientsByRisk,
    IReadOnlyList<AlertListItemDto> RecentAlerts,
    DateTime? LastMeasurementAt);
