using System.Net;
using System.Net.Http.Json;
using Vitalink.Tests.Infrastructure;
using Xunit;

namespace Vitalink.Tests.Alerts;

/// <summary>
/// The alerts center end to end (docs/05): visibility per role, read, acknowledge, resolve,
/// the bell count and the hardware command that a Critical alert creates.
/// </summary>
[Collection("api")]
public class AlertEndpointTests : IAsyncLifetime
{
    private readonly VitalinkApiFactory _factory;
    private (int doctor1, int doctor2, int patient1, int patient2, int caregiver1) _ids;
    private Guid _alertId;

    public AlertEndpointTests(VitalinkApiFactory factory) => _factory = factory;

    public async Task InitializeAsync()
    {
        SqlServerAvailability.Require();
        _factory.ResetDatabase();
        _ids = await TestSeed.SeedAsync(_factory.Services);
        await TestSeed.EnsureDeviceAsync(_factory.Services, AlertScenario.DeviceSerial, _ids.patient1);

        // one Critical alert through the AI path (the alerting path in AiPrimary mode)
        var machine = _factory.MachineClient(VitalinkApiFactory.AiKey);
        _alertId = await AlertScenario.OpenCriticalAlertAsync(machine, AlertScenario.DeviceSerial);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [SkippableFact]
    public async Task The_assigned_doctor_sees_the_alert_with_recipients_and_a_pending_command()
    {
        var client = await DoctorClient(TestSeed.Doctor1Email);

        var list = await client.GetAsync("/api/alerts");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        var page = await list.Content.ReadFromJsonAsync<AlertPage>();
        var item = Assert.Single(page!.Items);
        Assert.Equal(_alertId, item.AlertId);
        Assert.Equal("AI_ANOMALY", item.AlertType);
        Assert.Equal("Critical", item.Severity);
        Assert.Equal("Active", item.Status);
        Assert.False(item.IsRead);

        var detail = await client.GetAsync($"/api/alerts/{_alertId}");
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        var body = await detail.Content.ReadFromJsonAsync<AlertDetail>();
        Assert.Equal("AiModel", body!.TriggerKind);
        Assert.Contains(body.Recipients, r => r.UserId == _ids.patient1);            // the patient is notified
        Assert.Contains(body.Recipients, r => r.UserId == _ids.doctor1);             // responsible doctor
        var command = Assert.Single(body.HardwareCommands);
        Assert.Equal("ActivateAlert", command.CommandType);
        Assert.Equal("Pending", command.Status);                                     // no broker before phase 10
        Assert.Equal("AiModel", body.LastAssessment!.Source);
        Assert.Equal("stat-baseline", body.LastAssessment.ModelVersion);
    }

    [SkippableFact]
    public async Task The_bell_count_tracks_unread_alerts()
    {
        var client = await DoctorClient(TestSeed.Doctor1Email);

        var before = await client.GetFromJsonAsync<UnreadJson>("/api/alerts/unread-count");
        Assert.Equal(1, before!.UnreadCount);
        Assert.Equal(1, before.OpenCount);

        var read = await client.PostAsync($"/api/alerts/{_alertId}/read", null);
        Assert.Equal(HttpStatusCode.NoContent, read.StatusCode);

        var after = await client.GetFromJsonAsync<UnreadJson>("/api/alerts/unread-count");
        Assert.Equal(0, after!.UnreadCount);
        Assert.Equal(1, after.OpenCount); // still open, just read
    }

    [SkippableFact]
    public async Task Acknowledge_moves_the_alert_to_acknowledged_and_resolve_closes_it()
    {
        var client = await DoctorClient(TestSeed.Doctor1Email);

        var ack = await client.PostAsync($"/api/alerts/{_alertId}/acknowledge", null);
        Assert.Equal(HttpStatusCode.NoContent, ack.StatusCode);
        var afterAck = await client.GetFromJsonAsync<AlertDetail>($"/api/alerts/{_alertId}");
        Assert.Equal("Acknowledged", afterAck!.Status);
        Assert.True(afterAck.AcknowledgedByMe);
        Assert.Contains(afterAck.Recipients, r => r.UserId == _ids.doctor1 && r.AcknowledgedAt != null);

        var resolve = await client.PostAsync($"/api/alerts/{_alertId}/resolve", null);
        Assert.Equal(HttpStatusCode.NoContent, resolve.StatusCode);
        var afterResolve = await client.GetFromJsonAsync<AlertDetail>($"/api/alerts/{_alertId}");
        Assert.Equal("Resolved", afterResolve!.Status);
        Assert.NotNull(afterResolve.ResolvedAt);
        Assert.Equal(_ids.doctor1, afterResolve.ResolvedByUserId);
        Assert.Contains(afterResolve.HardwareCommands, c => c.CommandType == "CancelAlert");

        var again = await client.PostAsync($"/api/alerts/{_alertId}/resolve", null);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Contains("ALREADY_RESOLVED", await again.Content.ReadAsStringAsync());
    }

    [SkippableFact]
    public async Task The_patient_sees_their_own_alert()
    {
        var client = await DoctorClient(TestSeed.Patient1Email);
        var page = await client.GetFromJsonAsync<AlertPage>("/api/alerts");
        Assert.Equal(_alertId, Assert.Single(page!.Items).AlertId);

        var detail = await client.GetAsync($"/api/alerts/{_alertId}");
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
    }

    [SkippableFact]
    public async Task An_unassigned_doctor_sees_nothing_and_gets_404_on_the_detail()
    {
        var client = await DoctorClient(TestSeed.Doctor2Email);
        var page = await client.GetFromJsonAsync<AlertPage>("/api/alerts");
        Assert.Empty(page!.Items);

        var detail = await client.GetAsync($"/api/alerts/{_alertId}");
        Assert.Equal(HttpStatusCode.NotFound, detail.StatusCode);
    }

    [SkippableFact]
    public async Task A_caregiver_sees_a_critical_alert_only_after_consent()
    {
        // no link yet -> nothing
        var caregiver = await DoctorClient(TestSeed.Caregiver1Email);
        Assert.Empty((await caregiver.GetFromJsonAsync<AlertPage>("/api/alerts"))!.Items);

        // doctor links the caregiver, the patient consents
        var doctor = await DoctorClient(TestSeed.Doctor1Email);
        var link = await doctor.PostAsJsonAsync($"/api/patients/{_ids.patient1}/caregivers",
            new { caregiverEmail = TestSeed.Caregiver1Email, relationship = "ابنه", canReceiveCriticalAlerts = true });
        Assert.Equal(HttpStatusCode.Created, link.StatusCode);
        var assignmentId = (await link.Content.ReadFromJsonAsync<AssignmentJson>())!.AssignmentId;

        var patient = await DoctorClient(TestSeed.Patient1Email);
        Assert.Equal(HttpStatusCode.NoContent,
            (await patient.PostAsync($"/api/caregiver-links/{assignmentId}/consent", null)).StatusCode);

        // a NEW critical alert now snapshots the caregiver as a recipient
        var machine = _factory.MachineClient(VitalinkApiFactory.AiKey);
        await AlertScenario.PostAiAsync(machine,
            AlertScenario.AssessmentRequest(Guid.NewGuid(), AlertScenario.DeviceSerial, "Critical", spo2: 84));

        var alerts = await caregiver.GetFromJsonAsync<AlertPage>("/api/alerts");
        Assert.NotEmpty(alerts!.Items);
        var detail = await caregiver.GetFromJsonAsync<AlertDetail>($"/api/alerts/{alerts.Items[0].AlertId}");
        Assert.Contains(detail!.Recipients, r => r.UserId == _ids.caregiver1);
    }

    // ------------------------------------------------------------------ helpers

    private async Task<HttpClient> DoctorClient(string email)
    {
        var client = _factory.CreateClient();
        var token = await TestSeed.LoginAsync(client, email);
        return client.AsBearer(token);
    }

    private record AlertItem(Guid AlertId, string AlertType, string Severity, string Status, int OccurrenceCount, bool IsRead);
    private record AlertPage(List<AlertItem> Items, int Page, int PageSize, int TotalCount);
    private record Recipient(int UserId, string FullName, string Role, DateTime NotifiedAt, DateTime? ReadAt, DateTime? AcknowledgedAt);
    private record Assessment(long AssessmentId, string Source, string ModelVersion, string RiskLevel, string? Explanation);
    private record Command(Guid CommandId, int DeviceId, string CommandType, string Status, DateTime CreatedAt, DateTime ExpiresAt);
    private record AlertDetail(Guid AlertId, string AlertType, string Severity, string Status, string TriggerKind,
        DateTime? ResolvedAt, int? ResolvedByUserId, Assessment? TriggerAssessment, Assessment? LastAssessment,
        List<Recipient> Recipients, List<Command> HardwareCommands, bool AcknowledgedByMe, bool IsRead);
    private record UnreadJson(int UnreadCount, int OpenCount);
    private record AssignmentJson(int AssignmentId);
}
