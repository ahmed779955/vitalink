using System.Net;
using System.Net.Http.Json;

namespace Vitalink.Tests.Infrastructure;

/// <summary>
/// Drives the AI path so a test can produce a real alert: in AiPrimary mode only AI assessments
/// open alerts, so this is the normal way to get one (docs/09).
/// </summary>
public static class AlertScenario
{
    public const string DeviceSerial = "SIM-ALERT-001";

    public record AiResponse(long AssessmentId, long MeasurementId, Guid EventId, string RiskLevel,
        bool Duplicate, Guid? AlertId);

    public static HttpClient MachineClient(this VitalinkApiFactory factory, string apiKey)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", apiKey);
        return client;
    }

    public static object Payload(Guid eventId, string serial, double spo2 = 97, double heartRate = 80,
        DateTime? measuredAt = null) => new
    {
        eventId,
        deviceSerial = serial,
        source = "Simulator",
        sequence = 1,
        measuredAtUtc = measuredAt ?? DateTime.UtcNow.AddSeconds(-20),
        values = new object[]
        {
            new { type = "SpO2", value = spo2, unit = "%" },
            new { type = "HeartRate", value = heartRate, unit = "bpm" }
        }
    };

    public static object AssessmentRequest(Guid eventId, string serial, string riskLevel,
        bool withMeasurement = true, bool qualityFlag = false, bool reanalysis = false,
        string modelVersion = "stat-baseline", double spo2 = 97) => new
    {
        eventId,
        isReanalysis = reanalysis,
        measurement = withMeasurement ? Payload(eventId, serial, spo2) : null,
        assessment = new
        {
            modelVersion,
            riskLevel,
            riskScore = 0.71m,
            confidenceScore = 0.66m,
            explanation = "synthetic explanation for tests",
            assessedAtUtc = DateTime.UtcNow,
            qualityFlag
        }
    };

    /// <summary>Posts an AI verdict and asserts it was accepted (201 or 200).</summary>
    public static async Task<AiResponse> PostAiAsync(HttpClient client, object body)
    {
        var res = await client.PostAsJsonAsync("/api/ai/assessments", body);
        if (res.StatusCode is not (HttpStatusCode.Created or HttpStatusCode.OK))
            throw new InvalidOperationException(
                $"AI endpoint returned {(int)res.StatusCode}: {await res.Content.ReadAsStringAsync()}");
        return (await res.Content.ReadFromJsonAsync<AiResponse>())!;
    }

    /// <summary>Produces one Critical AI alert (Critical opens on the first reading).</summary>
    public static async Task<Guid> OpenCriticalAlertAsync(HttpClient machineClient, string serial)
    {
        var response = await PostAiAsync(machineClient,
            AssessmentRequest(Guid.NewGuid(), serial, "Critical", spo2: 86));
        return response.AlertId ?? throw new InvalidOperationException("No alert was opened by the AI path");
    }
}
