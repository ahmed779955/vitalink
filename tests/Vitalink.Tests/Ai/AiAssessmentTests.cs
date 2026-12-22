using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Vitalink.Tests.Infrastructure;
using Xunit;

namespace Vitalink.Tests.Ai;

/// <summary>
/// The AI endpoint (docs/09): ingest-if-new, idempotency, qualityFlag/reanalysis store-only,
/// AI_ANOMALY alerting, the AiPrimary/RulesPrimary switch and the silence fallback's shape.
/// </summary>
[Collection("api")]
public class AiAssessmentTests : IAsyncLifetime
{
    private readonly VitalinkApiFactory _factory;
    private (int doctor1, int doctor2, int patient1, int patient2, int caregiver1) _ids;

    public AiAssessmentTests(VitalinkApiFactory factory) => _factory = factory;

    public async Task InitializeAsync()
    {
        SqlServerAvailability.Require();
        _factory.ResetDatabase();
        _ids = await TestSeed.SeedAsync(_factory.Services);
        await TestSeed.EnsureDeviceAsync(_factory.Services, AlertScenario.DeviceSerial, _ids.patient1);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [SkippableFact]
    public async Task A_new_event_is_ingested_and_the_ai_verdict_is_stored()
    {
        var client = _factory.MachineClient(VitalinkApiFactory.AiKey);
        var eventId = Guid.NewGuid();

        var res = await client.PostAsJsonAsync("/api/ai/assessments",
            AlertScenario.AssessmentRequest(eventId, AlertScenario.DeviceSerial, "Normal"));

        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var body = await res.Content.ReadFromJsonAsync<AlertScenario.AiResponse>();
        Assert.Equal(eventId, body!.EventId);
        Assert.True(body.MeasurementId > 0);
        Assert.False(body.Duplicate);
        Assert.Null(body.AlertId); // Normal opens nothing

        // both assessments exist for that measurement: the built-in rules and the AI model
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<Vitalink.Infrastructure.Persistence.VitalinkDbContext>();
        var sources = await db.RiskAssessments.Where(r => r.MeasurementId == body.MeasurementId)
            .Select(r => r.Source).ToListAsync();
        Assert.Contains(Vitalink.Domain.Enums.AssessmentSource.RuleBased, sources);
        Assert.Contains(Vitalink.Domain.Enums.AssessmentSource.AiModel, sources);
    }

    [SkippableFact]
    public async Task A_retry_is_idempotent_and_does_not_touch_alerts_again()
    {
        var client = _factory.MachineClient(VitalinkApiFactory.AiKey);
        var eventId = Guid.NewGuid();
        var request = AlertScenario.AssessmentRequest(eventId, AlertScenario.DeviceSerial, "Critical", spo2: 86);

        var first = await client.PostAsJsonAsync("/api/ai/assessments", request);
        var firstBody = await first.Content.ReadFromJsonAsync<AlertScenario.AiResponse>();
        var second = await client.PostAsJsonAsync("/api/ai/assessments", request);
        var secondBody = await second.Content.ReadFromJsonAsync<AlertScenario.AiResponse>();

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.True(secondBody!.Duplicate);
        Assert.Equal(firstBody!.AssessmentId, secondBody.AssessmentId);

        var page = await AlertPageAsync();
        Assert.Equal(1, page.TotalCount);
        Assert.Equal(1, page.Items.Single().OccurrenceCount); // the retry did not count as a new occurrence
    }

    [SkippableFact]
    public async Task A_quality_flagged_assessment_is_stored_but_opens_no_alert()
    {
        var client = _factory.MachineClient(VitalinkApiFactory.AiKey);
        var res = await client.PostAsJsonAsync("/api/ai/assessments",
            AlertScenario.AssessmentRequest(Guid.NewGuid(), AlertScenario.DeviceSerial, "Critical",
                qualityFlag: true, spo2: 86));

        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var body = await res.Content.ReadFromJsonAsync<AlertScenario.AiResponse>();
        Assert.Null(body!.AlertId);
        Assert.Equal(0, (await AlertPageAsync()).TotalCount);
    }

    [SkippableFact]
    public async Task A_reanalysis_is_stored_but_opens_no_alert()
    {
        var client = _factory.MachineClient(VitalinkApiFactory.AiKey);
        var res = await client.PostAsJsonAsync("/api/ai/assessments",
            AlertScenario.AssessmentRequest(Guid.NewGuid(), AlertScenario.DeviceSerial, "Critical",
                reanalysis: true, modelVersion: "rpm-iforest@2026-12-20", spo2: 86));

        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var body = await res.Content.ReadFromJsonAsync<AlertScenario.AiResponse>();
        Assert.Null(body!.AlertId);
        Assert.Equal(0, (await AlertPageAsync()).TotalCount);
    }

    [SkippableFact]
    public async Task A_critical_ai_verdict_opens_one_alert_that_dedups_on_repeat()
    {
        var client = _factory.MachineClient(VitalinkApiFactory.AiKey);
        var alertId = await AlertScenario.OpenCriticalAlertAsync(client, AlertScenario.DeviceSerial);

        // a second, different reading with the same verdict updates the same alert
        var second = await AlertScenario.PostAiAsync(client,
            AlertScenario.AssessmentRequest(Guid.NewGuid(), AlertScenario.DeviceSerial, "Critical", spo2: 85));
        Assert.Equal(alertId, second.AlertId);

        var page = await AlertPageAsync();
        var item = Assert.Single(page.Items);
        Assert.Equal("AI_ANOMALY", item.AlertType);
        Assert.Equal("Critical", item.Severity);
        Assert.Equal(2, item.OccurrenceCount);
    }

    [SkippableFact]
    public async Task A_warning_verdict_needs_two_consecutive_readings()
    {
        var client = _factory.MachineClient(VitalinkApiFactory.AiKey);

        var first = await AlertScenario.PostAiAsync(client,
            AlertScenario.AssessmentRequest(Guid.NewGuid(), AlertScenario.DeviceSerial, "Warning"));
        Assert.Null(first.AlertId);

        var second = await AlertScenario.PostAiAsync(client,
            AlertScenario.AssessmentRequest(Guid.NewGuid(), AlertScenario.DeviceSerial, "Warning"));
        Assert.NotNull(second.AlertId);
    }

    [SkippableFact]
    public async Task Unknown_event_without_a_measurement_returns_404()
    {
        var client = _factory.MachineClient(VitalinkApiFactory.AiKey);
        var res = await client.PostAsJsonAsync("/api/ai/assessments",
            AlertScenario.AssessmentRequest(Guid.NewGuid(), AlertScenario.DeviceSerial, "Warning", withMeasurement: false));

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        Assert.Contains("MEASUREMENT_NOT_FOUND", await res.Content.ReadAsStringAsync());
    }

    [SkippableFact]
    public async Task A_wrong_ai_key_returns_401()
    {
        var client = _factory.MachineClient("not-the-ai-key");
        var res = await client.PostAsJsonAsync("/api/ai/assessments",
            AlertScenario.AssessmentRequest(Guid.NewGuid(), AlertScenario.DeviceSerial, "Normal"));
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    [SkippableFact]
    public async Task A_bad_risk_level_returns_400()
    {
        var client = _factory.MachineClient(VitalinkApiFactory.AiKey);
        var res = await client.PostAsJsonAsync("/api/ai/assessments",
            AlertScenario.AssessmentRequest(Guid.NewGuid(), AlertScenario.DeviceSerial, "VeryBad"));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [SkippableFact]
    public async Task RulesPrimary_suppresses_ai_alerts_and_lets_the_rules_alert()
    {
        using var factory = new RulesPrimaryFactory();
        factory.ResetDatabase();
        var ids = await TestSeed.SeedAsync(factory.Services);
        await TestSeed.EnsureDeviceAsync(factory.Services, AlertScenario.DeviceSerial, ids.patient1);

        var ai = factory.MachineClient(VitalinkApiFactory.AiKey);
        var aiResponse = await AlertScenario.PostAiAsync(ai,
            AlertScenario.AssessmentRequest(Guid.NewGuid(), AlertScenario.DeviceSerial, "Critical", spo2: 86));
        Assert.Null(aiResponse.AlertId); // AI is informational in RulesPrimary

        // the same reading through the rule path (POST /api/measurements) does alert
        var machine = factory.MachineClient(VitalinkApiFactory.IngestionKey);
        var ingest = await machine.PostAsJsonAsync("/api/measurements",
            AlertScenario.Payload(Guid.NewGuid(), AlertScenario.DeviceSerial, spo2: 86));
        Assert.Equal(HttpStatusCode.Created, ingest.StatusCode);

        var client = factory.CreateClient();
        var token = await TestSeed.LoginAsync(client, TestSeed.Doctor1Email);
        var page = await client.AsBearer(token).GetAsync("/api/alerts");
        var body = await page.Content.ReadFromJsonAsync<AlertPage>();
        var item = Assert.Single(body!.Items);
        Assert.Equal("SPO2_LOW", item.AlertType);

        var detail = await client.AsBearer(token).GetAsync($"/api/alerts/{item.AlertId}");
        var detailBody = await detail.Content.ReadFromJsonAsync<AlertDetail>();
        Assert.Equal("Rule", detailBody!.TriggerKind);
    }

    // ------------------------------------------------------------------ helpers

    private async Task<HttpClient> DoctorClient()
    {
        var client = _factory.CreateClient();
        var token = await TestSeed.LoginAsync(client, TestSeed.Doctor1Email);
        return client.AsBearer(token);
    }

    private async Task<AlertPage> AlertPageAsync()
    {
        var client = await DoctorClient();
        var res = await client.GetAsync("/api/alerts");
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<AlertPage>())!;
    }

    private record AlertItem(Guid AlertId, int PatientId, string PatientName, string AlertType, string Severity,
        string Status, string Message, int OccurrenceCount, DateTime OpenedAt, DateTime LastSeenAt,
        bool AcknowledgedByMe, bool IsRead);

    private record AlertPage(List<AlertItem> Items, int Page, int PageSize, int TotalCount);

    private record AlertDetail(Guid AlertId, string AlertType, string TriggerKind, string Status);

    private sealed class RulesPrimaryFactory : VitalinkApiFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?> { ["AlertPolicy:Mode"] = "RulesPrimary" }));
        }
    }
}
