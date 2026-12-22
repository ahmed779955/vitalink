using System.Net;
using System.Net.Http.Json;
using Vitalink.Tests.Infrastructure;
using Xunit;

namespace Vitalink.Tests.Dashboard;

/// <summary>Dashboard summary (docs/05): counts, risk distribution and recent alerts for the doctor's patients only.</summary>
[Collection("api")]
public class DashboardSummaryTests : IAsyncLifetime
{
    private readonly VitalinkApiFactory _factory;
    private (int doctor1, int doctor2, int patient1, int patient2, int caregiver1) _ids;

    public DashboardSummaryTests(VitalinkApiFactory factory) => _factory = factory;

    public async Task InitializeAsync()
    {
        SqlServerAvailability.Require();
        _factory.ResetDatabase();
        _ids = await TestSeed.SeedAsync(_factory.Services);
        await TestSeed.EnsureDeviceAsync(_factory.Services, AlertScenario.DeviceSerial, _ids.patient1);

        var machine = _factory.MachineClient(VitalinkApiFactory.AiKey);
        await AlertScenario.PostAiAsync(machine,
            AlertScenario.AssessmentRequest(Guid.NewGuid(), AlertScenario.DeviceSerial, "Critical", spo2: 86));
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [SkippableFact]
    public async Task The_summary_counts_only_the_doctors_patients()
    {
        var client = _factory.CreateClient();
        var token = await TestSeed.LoginAsync(client, TestSeed.Doctor1Email);
        var summary = await client.AsBearer(token).GetFromJsonAsync<Summary>("/api/dashboard/summary");

        Assert.NotNull(summary);
        Assert.Equal(1, summary!.PatientsCount);              // doctor1 has patient1 only in the test world
        Assert.Equal(1, summary.ActiveAlerts.Critical);
        Assert.Equal(0, summary.ActiveAlerts.Warning);
        Assert.Equal(1, summary.Devices.Total);
        Assert.Equal(1, summary.Devices.Online);
        Assert.Equal(1, summary.PatientsByRisk.Critical);
        Assert.Single(summary.RecentAlerts);
        Assert.NotNull(summary.LastMeasurementAt);
    }

    [SkippableFact]
    public async Task A_doctor_without_patients_gets_an_empty_summary()
    {
        var client = _factory.CreateClient();
        var token = await TestSeed.LoginAsync(client, TestSeed.Doctor2Email);
        var summary = await client.AsBearer(token).GetFromJsonAsync<Summary>("/api/dashboard/summary");

        Assert.Equal(0, summary!.PatientsCount);
        Assert.Equal(0, summary.ActiveAlerts.Critical);
        Assert.Empty(summary.RecentAlerts);
        Assert.Equal(0, summary.PatientsByRisk.Critical);
    }

    [SkippableFact]
    public async Task Patients_cannot_read_the_dashboard()
    {
        var client = _factory.CreateClient();
        var token = await TestSeed.LoginAsync(client, TestSeed.Patient1Email);
        var res = await client.AsBearer(token).GetAsync("/api/dashboard/summary");
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
    }

    private record Counts(int Critical, int Warning);
    private record Devices(int Online, int Offline, int Total);
    private record Risk(int Normal, int Warning, int Critical, int Unknown);
    private record AlertRow(Guid AlertId, string AlertType, string Severity, string Status);
    private record Summary(int PatientsCount, Counts ActiveAlerts, Devices Devices, Risk PatientsByRisk,
        List<AlertRow> RecentAlerts, DateTime? LastMeasurementAt);
}
