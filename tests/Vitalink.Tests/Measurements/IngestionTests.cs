using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Vitalink.Domain.Enums;
using Vitalink.Infrastructure.Persistence;
using Vitalink.Tests.Infrastructure;
using Xunit;

namespace Vitalink.Tests.Measurements;

/// <summary>
/// Idempotent ingestion (docs/05 + docs/07). Runs on SQL Server: the duplicate guarantees are
/// enforced by a unique index and SQL error numbers (2601/2627), which a fake provider would not prove.
/// </summary>
[Collection("api")]
public class IngestionTests : IAsyncLifetime
{
    private const string DeviceSerial = "SIM-TEST-001";
    private const string UnlinkedSerial = "SIM-TEST-UNLINKED";

    private readonly VitalinkApiFactory _factory;
    private (int doctor1, int doctor2, int patient1, int patient2, int caregiver1) _ids;

    public IngestionTests(VitalinkApiFactory factory) => _factory = factory;

    public async Task InitializeAsync()
    {
        SqlServerAvailability.Require();
        _factory.ResetDatabase();
        _ids = await TestSeed.SeedAsync(_factory.Services);
        await TestSeed.EnsureDeviceAsync(_factory.Services, DeviceSerial, _ids.patient1);
        await TestSeed.EnsureDeviceAsync(_factory.Services, UnlinkedSerial, null);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    // ------------------------------------------------------------------ happy path

    [SkippableFact]
    public async Task Valid_reading_is_stored_and_returns_201()
    {
        var eventId = Guid.NewGuid();
        var res = await MachineClient().PostAsJsonAsync("/api/measurements", Payload(eventId));

        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var body = await res.Content.ReadFromJsonAsync<IngestJson>();
        Assert.NotNull(body);
        Assert.True(body!.MeasurementId > 0);
        Assert.Equal(eventId, body.EventId);
        Assert.False(body.Duplicate);
        Assert.Equal("Normal", body.RiskLevel);
        Assert.Null(body.AlertId); // AiPrimary mode: rules alone do not open alerts (docs/09)

        var stored = await Db(db => db.Measurements.Include(m => m.Values)
            .SingleAsync(m => m.EventId == eventId));
        Assert.Equal(_ids.patient1, stored.PatientId); // patient comes from the device, never the body
        Assert.Equal(MeasurementSource.Simulator, stored.Source);
        Assert.Equal(2, stored.Values.Count);
    }

    [SkippableFact]
    public async Task Ingestion_updates_the_device_heartbeat()
    {
        await MachineClient().PostAsJsonAsync("/api/measurements", Payload(Guid.NewGuid()));

        var device = await Db(db => db.Devices.SingleAsync(d => d.SerialNumber == DeviceSerial));
        Assert.NotNull(device.LastSeenAt);
        Assert.Equal(ConnectionStatus.Online, device.ConnectionStatus);
    }

    [SkippableFact]
    public async Task Fahrenheit_is_stored_in_celsius()
    {
        var eventId = Guid.NewGuid();
        var payload = new
        {
            eventId,
            deviceSerial = DeviceSerial,
            source = "Simulator",
            measuredAtUtc = DateTime.UtcNow.AddSeconds(-30),
            values = new object[] { new { type = "Temperature", value = 98.6, unit = "F" } }
        };
        var res = await MachineClient().PostAsJsonAsync("/api/measurements", payload);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);

        var measurement = await Db(db => db.Measurements.Include(m => m.Values)
            .SingleAsync(m => m.EventId == eventId));
        Assert.Equal(37m, Math.Round(measurement.Values.Single().Value, 2));
    }

    // ------------------------------------------------------------------ idempotency

    [SkippableFact]
    public async Task Identical_retry_returns_200_and_creates_no_second_measurement()
    {
        var eventId = Guid.NewGuid();
        var payload = Payload(eventId);

        var first = await MachineClient().PostAsJsonAsync("/api/measurements", payload);
        var firstBody = await first.Content.ReadFromJsonAsync<IngestJson>();
        var second = await MachineClient().PostAsJsonAsync("/api/measurements", payload);
        var secondBody = await second.Content.ReadFromJsonAsync<IngestJson>();

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.True(secondBody!.Duplicate);
        Assert.Equal(firstBody!.MeasurementId, secondBody.MeasurementId);
        Assert.Equal(1, await Db(db => db.Measurements.CountAsync(m => m.EventId == eventId)));
        Assert.Equal(2, await Db(db => db.MeasurementValues.CountAsync()));
    }

    [SkippableFact]
    public async Task Reusing_an_event_id_with_different_content_returns_409()
    {
        var eventId = Guid.NewGuid();
        await MachineClient().PostAsJsonAsync("/api/measurements", Payload(eventId));

        var res = await MachineClient().PostAsJsonAsync("/api/measurements", Payload(eventId, heartRate: 120));

        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
        Assert.Contains("DUPLICATE_EVENT_PAYLOAD_MISMATCH", await res.Content.ReadAsStringAsync());
    }

    [SkippableFact]
    public async Task Two_concurrent_requests_with_the_same_event_id_store_one_measurement()
    {
        var eventId = Guid.NewGuid();
        var payload = Payload(eventId);
        var client = MachineClient();

        var responses = await Task.WhenAll(
            client.PostAsJsonAsync("/api/measurements", payload),
            client.PostAsJsonAsync("/api/measurements", payload));

        var codes = responses.Select(r => r.StatusCode).OrderBy(c => (int)c).ToList();
        Assert.Equal(new[] { HttpStatusCode.Created, HttpStatusCode.OK }, codes); // one insert, one duplicate
        Assert.Equal(1, await Db(db => db.Measurements.CountAsync(m => m.EventId == eventId)));
    }

    // ------------------------------------------------------------------ auth + validation gates

    [SkippableFact]
    public async Task Missing_or_wrong_api_key_returns_401()
    {
        var noKey = await _factory.CreateClient().PostAsJsonAsync("/api/measurements", Payload(Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.Unauthorized, noKey.StatusCode);

        var wrongKeyClient = _factory.CreateClient();
        wrongKeyClient.DefaultRequestHeaders.Add("X-Api-Key", "not-the-key");
        var wrongKey = await wrongKeyClient.PostAsJsonAsync("/api/measurements", Payload(Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.Unauthorized, wrongKey.StatusCode);
        Assert.Contains("INVALID_API_KEY", await wrongKey.Content.ReadAsStringAsync());
    }

    [SkippableFact]
    public async Task Unknown_device_serial_returns_404()
    {
        var res = await MachineClient().PostAsJsonAsync("/api/measurements",
            Payload(Guid.NewGuid(), serial: "SIM-DOES-NOT-EXIST"));
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        Assert.Contains("DEVICE_NOT_FOUND", await res.Content.ReadAsStringAsync());
    }

    [SkippableFact]
    public async Task Device_without_a_patient_returns_422()
    {
        var res = await MachineClient().PostAsJsonAsync("/api/measurements",
            Payload(Guid.NewGuid(), serial: UnlinkedSerial));
        Assert.Equal((HttpStatusCode)422, res.StatusCode);
        Assert.Contains("DEVICE_NOT_LINKED", await res.Content.ReadAsStringAsync());
    }

    [SkippableFact]
    public async Task Unsupported_unit_returns_400_with_the_specific_code()
    {
        var res = await MachineClient().PostAsJsonAsync("/api/measurements", new
        {
            eventId = Guid.NewGuid(),
            deviceSerial = DeviceSerial,
            source = "Simulator",
            measuredAtUtc = DateTime.UtcNow.AddSeconds(-10),
            values = new object[] { new { type = "HeartRate", value = 80, unit = "kg" } }
        });

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Contains("UNIT_NOT_SUPPORTED", await res.Content.ReadAsStringAsync());
    }

    [SkippableFact]
    public async Task Impossible_sensor_value_returns_400()
    {
        var res = await MachineClient().PostAsJsonAsync("/api/measurements", new
        {
            eventId = Guid.NewGuid(),
            deviceSerial = DeviceSerial,
            source = "Simulator",
            measuredAtUtc = DateTime.UtcNow.AddSeconds(-10),
            values = new object[] { new { type = "SpO2", value = 150, unit = "%" } }
        });

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Contains("VALUE_OUT_OF_SENSOR_RANGE", await res.Content.ReadAsStringAsync());
    }

    [SkippableFact]
    public async Task Reading_from_the_future_returns_400()
    {
        var res = await MachineClient().PostAsJsonAsync("/api/measurements", new
        {
            eventId = Guid.NewGuid(),
            deviceSerial = DeviceSerial,
            source = "Simulator",
            measuredAtUtc = DateTime.UtcNow.AddHours(2),
            values = new object[] { new { type = "HeartRate", value = 80, unit = "bpm" } }
        });

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Contains("VALIDATION_FAILED", await res.Content.ReadAsStringAsync());
    }

    [SkippableFact]
    public async Task A_critical_rule_reading_is_assessed_critical_without_opening_an_alert_in_ai_primary_mode()
    {
        var res = await MachineClient().PostAsJsonAsync("/api/measurements", new
        {
            eventId = Guid.NewGuid(),
            deviceSerial = DeviceSerial,
            source = "Simulator",
            measuredAtUtc = DateTime.UtcNow.AddSeconds(-10),
            values = new object[] { new { type = "SpO2", value = 85, unit = "%" } }
        });

        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var body = await res.Content.ReadFromJsonAsync<IngestJson>();
        Assert.Equal("Critical", body!.RiskLevel);
        Assert.Null(body.AlertId);
        Assert.Equal(0, await Db(db => db.Alerts.CountAsync(a => a.PatientId == _ids.patient1)));

        var assessment = await Db(db => db.RiskAssessments.OrderByDescending(r => r.Id).FirstAsync());
        Assert.Equal(AssessmentSource.RuleBased, assessment.Source);
        Assert.Equal("rules-v1", assessment.ModelVersion);
        Assert.Equal(RiskLevel.Critical, assessment.RiskLevel);
        Assert.Contains("SPO2_LOW", assessment.FindingsJson);
    }

    // ------------------------------------------------------------------ helpers

    private HttpClient MachineClient()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", VitalinkApiFactory.IngestionKey);
        return client;
    }

    private static object Payload(Guid eventId, string serial = DeviceSerial, double heartRate = 85,
        DateTime? measuredAt = null) => new
    {
        eventId,
        deviceSerial = serial,
        source = "Simulator",
        sequence = 42,
        measuredAtUtc = measuredAt ?? DateTime.UtcNow.AddSeconds(-30),
        values = new object[]
        {
            new { type = "HeartRate", value = heartRate, unit = "bpm" },
            new { type = "SpO2", value = 97, unit = "%" }
        }
    };

    private async Task<T> Db<T>(Func<VitalinkDbContext, Task<T>> read)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VitalinkDbContext>();
        return await read(db);
    }

    private record IngestJson(long MeasurementId, Guid EventId, bool Duplicate, string? RiskLevel, Guid? AlertId);
}
