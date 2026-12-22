using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Vitalink.Infrastructure.Persistence;
using Vitalink.Tests.Infrastructure;
using Xunit;

namespace Vitalink.Tests.Measurements;

/// <summary>
/// Measurement reads: access matrix, latest values, downsampled series (docs/05).
/// Runs on SQL Server so the EF queries themselves are proven, not just the controller.
/// </summary>
[Collection("api")]
public class MeasurementReadTests : IAsyncLifetime
{
    private const string DeviceSerial = "SIM-READ-001";

    private readonly VitalinkApiFactory _factory;
    private (int doctor1, int doctor2, int patient1, int patient2, int caregiver1) _ids;

    public MeasurementReadTests(VitalinkApiFactory factory) => _factory = factory;

    public async Task InitializeAsync()
    {
        SqlServerAvailability.Require();
        _factory.ResetDatabase();
        _ids = await TestSeed.SeedAsync(_factory.Services);
        await TestSeed.EnsureDeviceAsync(_factory.Services, DeviceSerial, _ids.patient1);

        // Six readings, one hour apart, through the real ingestion pipeline.
        var client = MachineClient();
        for (var i = 5; i >= 0; i--)
        {
            var res = await client.PostAsJsonAsync("/api/measurements", new
            {
                eventId = Guid.NewGuid(),
                deviceSerial = DeviceSerial,
                source = "Simulator",
                measuredAtUtc = DateTime.UtcNow.AddHours(-i).AddMinutes(-1),
                values = new object[]
                {
                    new { type = "HeartRate", value = 70 + i, unit = "bpm" },
                    new { type = "SpO2", value = 95 + i, unit = "%" }
                }
            });
            Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        }
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [SkippableFact]
    public async Task Measurement_types_need_a_token_and_are_listed_by_code()
    {
        var anonymous = await _factory.CreateClient().GetAsync("/api/measurement-types");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);

        var client = _factory.CreateClient();
        var token = await TestSeed.LoginAsync(client, TestSeed.Doctor1Email);
        var res = await client.AsBearer(token).GetAsync("/api/measurement-types");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);

        var types = await res.Content.ReadFromJsonAsync<List<TypeJson>>();
        Assert.Contains(types!, t => t.Code == "HeartRate" && t.Unit == "bpm");
        Assert.Contains(types!, t => t.Code == "BloodGlucose" && t.Unit == "mg/dL");
        Assert.Equal(9, types!.Count); // the reference set seeded by the migration
    }

    [SkippableFact]
    public async Task Assigned_doctor_reads_the_measurement_list()
    {
        var client = await DoctorClient();
        var res = await client.GetAsync($"/api/patients/{_ids.patient1}/measurements?pageSize=10");

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var page = await res.Content.ReadFromJsonAsync<PageJson>();
        Assert.Equal(6, page!.TotalCount);
        Assert.Equal(6, page.Items.Count);
        Assert.All(page.Items, i => Assert.Equal(2, i.Values.Count));
        Assert.All(page.Items, i => Assert.False(string.IsNullOrEmpty(i.RiskLevel)));
        // newest first
        Assert.True(page.Items[0].MeasuredAtUtc > page.Items[^1].MeasuredAtUtc);
    }

    [SkippableFact]
    public async Task A_doctor_without_an_assignment_gets_404_not_403()
    {
        var client = _factory.CreateClient();
        var token = await TestSeed.LoginAsync(client, TestSeed.Doctor2Email);
        var res = await client.AsBearer(token).GetAsync($"/api/patients/{_ids.patient1}/measurements");
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }

    [SkippableFact]
    public async Task A_caregiver_without_consent_gets_404()
    {
        var client = _factory.CreateClient();
        var token = await TestSeed.LoginAsync(client, TestSeed.Caregiver1Email);
        var res = await client.AsBearer(token).GetAsync($"/api/patients/{_ids.patient1}/measurements/latest");
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }

    [SkippableFact]
    public async Task Latest_returns_one_value_per_type()
    {
        var client = await DoctorClient();
        var res = await client.GetAsync($"/api/patients/{_ids.patient1}/measurements/latest");

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var latest = await res.Content.ReadFromJsonAsync<LatestJson>();
        Assert.NotNull(latest!.MeasuredAtUtc);
        Assert.Equal(2, latest.Values.Count);
        // the newest reading was i = 0 -> HeartRate 70, SpO2 95
        Assert.Equal(70m, latest.Values.Single(v => v.Type == "HeartRate").Value);
        Assert.Equal(95m, latest.Values.Single(v => v.Type == "SpO2").Value);
        Assert.False(string.IsNullOrEmpty(latest.LatestRiskLevel));
    }

    [SkippableFact]
    public async Task Series_is_downsampled_to_the_requested_point_count()
    {
        var client = await DoctorClient();
        var res = await client.GetAsync(
            $"/api/patients/{_ids.patient1}/series?types=HeartRate&maxPoints=10");

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var series = await res.Content.ReadFromJsonAsync<List<SeriesJson>>();
        var heartRate = Assert.Single(series!);
        Assert.Equal("HeartRate", heartRate.Type);
        Assert.Equal("bpm", heartRate.Unit);
        Assert.NotEmpty(heartRate.Points);
        Assert.True(heartRate.Points.Count <= 10);
        // ascending in time
        for (var i = 1; i < heartRate.Points.Count; i++)
            Assert.True(heartRate.Points[i].T >= heartRate.Points[i - 1].T);
    }

    [SkippableFact]
    public async Task Series_rejects_an_unknown_type()
    {
        var client = await DoctorClient();
        var res = await client.GetAsync($"/api/patients/{_ids.patient1}/series?types=Nope");
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Contains("UNKNOWN_MEASUREMENT_TYPE", await res.Content.ReadAsStringAsync());
    }

    // ------------------------------------------------------------------ helpers

    private HttpClient MachineClient()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", VitalinkApiFactory.IngestionKey);
        return client;
    }

    private async Task<HttpClient> DoctorClient()
    {
        var client = _factory.CreateClient();
        var token = await TestSeed.LoginAsync(client, TestSeed.Doctor1Email);
        return client.AsBearer(token);
    }

    private record TypeJson(string Code, string DisplayName, string Unit);
    private record ValueJson(string Type, decimal Value, string Unit);
    private record ItemJson(long MeasurementId, DateTime MeasuredAtUtc, string Source, List<ValueJson> Values, string? RiskLevel);
    private record PageJson(List<ItemJson> Items, int Page, int PageSize, int TotalCount);
    private record LatestJson(DateTime? MeasuredAtUtc, string? LatestRiskLevel, List<ValueJson> Values);
    private record PointJson(DateTime T, decimal V);
    private record SeriesJson(string Type, string Unit, List<PointJson> Points);
}
