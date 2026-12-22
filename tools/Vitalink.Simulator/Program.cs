using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Vitalink.Simulator;

/// <summary>
/// Sensor simulator for the VITALINK demo (docs/07). It only speaks the public HTTP contracts:
///  - default: POST /api/measurements on the backend (X-Api-Key = ingestion key)
///  - --via-ai: POST /ingest on the AI service, which forwards to POST /api/ai/assessments
/// Every reading gets a new eventId, so retries and replays are idempotent by design.
/// No secret is hardcoded: keys come from --key / --ai-key or environment variables.
/// </summary>
public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        var options = Options.Parse(args);
        if (options.ShowHelp)
        {
            Options.PrintHelp();
            return 0;
        }

        Console.WriteLine($"VITALINK simulator | scenario={options.Scenario} device={options.Device} " +
                          $"api={options.Api} via-ai={(options.ViaAi ?? "no")} interval={options.IntervalSeconds}s");

        using var handler = new HttpClientHandler
        {
            // local dev certificate only - never do this against a real deployment
            ServerCertificateCustomValidationCallback = (_, _, _, _) => true
        };
        using var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(15) };

        var runner = new ScenarioRunner(http, options);
        var exitCode = options.Multi > 1
            ? await Task.WhenAll(Enumerable.Range(0, options.Multi)
                .Select(i => runner.RunDeviceAsync($"{options.DevicePrefix}-{i + 1:000}")))
                .ContinueWith(t => t.Result.Max())
            : await runner.RunDeviceAsync(options.Device);

        return exitCode;
    }
}

public sealed record Options(
    string Api, string? Key, string Device, string DevicePrefix, string Scenario,
    int IntervalSeconds, int Multi, string? ViaAi, string? AiKey, int Readings, bool ShowHelp)
{
    public static Options Parse(string[] args)
    {
        string? Get(string name)
        {
            var i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        var api = Get("--api") ?? "https://localhost:7254";
        var device = Get("--device") ?? "SIM-001";
        var scenario = (Get("--scenario") ?? "normal").ToLowerInvariant();
        var interval = int.TryParse(Get("--interval"), out var i2) ? Math.Max(0, i2) : 2;
        var multi = int.TryParse(Get("--multi"), out var m) ? Math.Max(1, m) : 1;
        var readings = int.TryParse(Get("--readings"), out var r) ? Math.Max(0, r) : 0;

        return new Options(
            api.TrimEnd('/'),
            Get("--key") ?? Environment.GetEnvironmentVariable("VITALINK_INGESTION_KEY"),
            device,
            device.Contains('-') ? device[..device.LastIndexOf('-')] : device,
            scenario,
            interval,
            multi,
            Get("--via-ai")?.TrimEnd('/'),
            Get("--ai-key") ?? Environment.GetEnvironmentVariable("VITALINK_AI_INTAKE_KEY"),
            readings,
            args.Contains("--help") || args.Contains("-h"));
    }

    public static void PrintHelp() => Console.WriteLine("""
        VITALINK simulator (docs/07)

        Options:
          --api <url>          backend base url           (default https://localhost:7254)
          --key <key>          ingestion key              (or VITALINK_INGESTION_KEY)
          --via-ai <url>       send readings to the AI service /ingest instead of the backend
          --ai-key <key>       AI service intake key      (or VITALINK_AI_INTAKE_KEY)
          --device <serial>    device serial              (default SIM-001)
          --scenario <name>    normal | drift-warning | critical-spike | flapping |
                               offline-replay | duplicate-storm | bad-data
          --interval <sec>     seconds between readings   (default 2)
          --multi <n>          run n simulated devices    (serial suffix -001, -002, ...)
          --readings <n>       stop after n readings      (default 0 = run until Ctrl+C)

        Exit code is non-zero when a request returns an unexpected status.
        """);
}

public sealed class ScenarioRunner
{
    private static readonly string[] ValueNames =
        { "HeartRate", "SpO2", "Temperature", "SystolicBloodPressure", "DiastolicBloodPressure" };

    private readonly HttpClient _http;
    private readonly Options _options;
    private readonly Random _random = new();
    private int _unexpected;

    public ScenarioRunner(HttpClient http, Options options)
    {
        _http = http; _options = options;
    }

    private sealed record Reading(Guid EventId, string Device, int Sequence, DateTime MeasuredAtUtc,
        Dictionary<string, double> Values);

    public async Task<int> RunDeviceAsync(string device)
    {
        return _options.Scenario switch
        {
            "normal" => await RunStreamAsync(device, Normal),
            "drift-warning" => await RunStreamAsync(device, DriftWarning),
            "critical-spike" => await RunStreamAsync(device, CriticalSpike),
            "flapping" => await RunStreamAsync(device, Flapping),
            "offline-replay" => await OfflineReplayAsync(device),
            "duplicate-storm" => await DuplicateStormAsync(device),
            "bad-data" => await BadDataAsync(device),
            _ => UnknownScenario(device)
        };
    }

    private int UnknownScenario(string device)
    {
        Console.WriteLine($"unknown scenario for {device}; use --help to list them");
        return 2;
    }

    // ------------------------------------------------------------------ scenarios

    private (double Hr, double Spo2, double Temp, double Sys, double Dia) Normal(int step) =>
        (72 + Noise(3), 97 + Noise(1), 36.7 + Noise(0.2), 120 + Noise(4), 78 + Noise(3));

    private (double, double, double, double, double) DriftWarning(int step)
    {
        var drift = Math.Min(step * 0.6, 8); // oxygen slowly falls into the warning band
        return (76 + drift + Noise(2), 97 - drift + Noise(0.8), 36.8 + Noise(0.2), 130 + Noise(4), 84 + Noise(3));
    }

    private (double, double, double, double, double) CriticalSpike(int step) =>
        step is >= 15 and < 22 // warm-up first so window-based models can score
            ? (150 + Noise(3), 85 + Noise(1), 37.4 + Noise(0.2), 175 + Noise(5), 108 + Noise(4))
            : Normal(step);

    private (double, double, double, double, double) Flapping(int step) =>
        step % 2 == 0 ? Normal(step) : (112 + Noise(3), 90 + Noise(1), 37.1 + Noise(0.2), 145 + Noise(4), 92 + Noise(3));

    private double Noise(double sigma) => (_random.NextDouble() - 0.5) * 2 * sigma;

    private async Task<int> RunStreamAsync(string device, Func<int, (double Hr, double Spo2, double Temp, double Sys, double Dia)> pattern)
    {
        var sequence = 0;
        var sw = Stopwatch.StartNew();
        while (!Console.IsInputRedirected || _options.Readings == 0 || sequence < _options.Readings)
        {
            if (_options.Readings > 0 && sequence >= _options.Readings) break;
            var (hr, spo2, temp, sys, dia) = pattern(sequence);
            var reading = new Reading(Guid.NewGuid(), device, ++sequence, DateTime.UtcNow,
                new Dictionary<string, double>
                {
                    ["HeartRate"] = Math.Round(hr, 0),
                    ["SpO2"] = Math.Round(Math.Clamp(spo2, 80, 100), 0),
                    ["Temperature"] = Math.Round(temp, 1),
                    ["SystolicBloodPressure"] = Math.Round(sys, 0),
                    ["DiastolicBloodPressure"] = Math.Round(dia, 0)
                });

            var status = await SendAsync(reading);
            Report(reading, status, sw.Elapsed);
            if (_options.IntervalSeconds > 0) await Task.Delay(TimeSpan.FromSeconds(_options.IntervalSeconds));
        }
        return _unexpected == 0 ? 0 : 1;
    }

    /// <summary>Buffers readings while the API is unreachable, then replays them in order with the same eventIds.</summary>
    private async Task<int> OfflineReplayAsync(string device)
    {
        var queue = new List<Reading>();
        Console.WriteLine("phase 1: API unreachable - readings are buffered locally");

        for (var i = 0; i < 5; i++)
        {
            var (hr, spo2, temp, sys, dia) = Normal(i);
            var reading = MakeReading(device, i + 1, hr, spo2, temp, sys, dia);
            queue.Add(reading);
            Console.WriteLine($"  buffered {reading.EventId.ToString()[..8]} ({queue.Count} in queue)");
            await Task.Delay(300);
        }

        Console.WriteLine("phase 2: API back - replaying the buffered readings in order (same eventIds)");
        var sent = 0; var duplicates = 0; var failed = 0;
        foreach (var reading in queue)
        {
            var status = await SendAsync(reading);
            if (status == HttpStatusCode.Created) sent++;
            else if (status == HttpStatusCode.OK) duplicates++;
            else failed++;
            Report(reading, status, TimeSpan.Zero);
        }

        Console.WriteLine($"replay summary: created={sent} duplicates={duplicates} failed={failed}");
        return failed == 0 && _unexpected == 0 ? 0 : 1;
    }

    /// <summary>Same event five times: the backend must answer 1x201 and 4x200 with no duplicate row.</summary>
    private async Task<int> DuplicateStormAsync(string device)
    {
        var reading = MakeReading(device, 1, 74, 97, 36.7, 122, 80);
        var created = 0; var duplicates = 0;
        for (var i = 0; i < 5; i++)
        {
            var status = await SendAsync(reading);
            if (status == HttpStatusCode.Created) created++;
            else if (status == HttpStatusCode.OK) duplicates++;
            Report(reading, status, TimeSpan.Zero);
        }
        Console.WriteLine($"duplicate storm summary: created={created} (expected 1) duplicates={duplicates} (expected 4)");
        return created == 1 && duplicates == 4 ? 0 : 1;
    }

    /// <summary>Invalid payloads: the documented 400/404/409/422 answers must come back.</summary>
    private async Task<int> BadDataAsync(string device)
    {
        var cases = new (string Name, object Body, HttpStatusCode Expected)[]
        {
            ("unknown measurement type", Raw(device, new[] { new { type = "BloodPressure", value = 120, unit = "mmHg" } }),
                HttpStatusCode.BadRequest),
            ("unsupported unit", Raw(device, new[] { new { type = "HeartRate", value = 80, unit = "kg" } }),
                HttpStatusCode.BadRequest),
            ("impossible value", Raw(device, new[] { new { type = "SpO2", value = 150, unit = "%" } }),
                HttpStatusCode.BadRequest),
            ("unknown device", Raw("SIM-DOES-NOT-EXIST", new[] { new { type = "HeartRate", value = 80, unit = "bpm" } }),
                HttpStatusCode.NotFound),
            ("future timestamp", new
            {
                eventId = Guid.NewGuid(), deviceSerial = device, source = "Simulator",
                measuredAtUtc = DateTime.UtcNow.AddHours(3),
                values = new[] { new { type = "HeartRate", value = 80, unit = "bpm" } }
            }, HttpStatusCode.BadRequest)
        };

        foreach (var (name, body, expected) in cases)
        {
            var status = await SendRawAsync(body);
            var ok = status == expected;
            if (!ok) _unexpected++;
            Console.WriteLine($"  {name,-26} -> {(int)status} {(ok ? "OK" : $"EXPECTED {(int)expected}")}");
        }
        return _unexpected == 0 ? 0 : 1;
    }

    private static object Raw(string device, object[] values) => new
    {
        eventId = Guid.NewGuid(), deviceSerial = device, source = "Simulator",
        measuredAtUtc = DateTime.UtcNow.AddSeconds(-5), values
    };

    private static Reading MakeReading(string device, int sequence, double hr, double spo2, double temp, double sys, double dia) =>
        new(Guid.NewGuid(), device, sequence, DateTime.UtcNow, new Dictionary<string, double>
        {
            ["HeartRate"] = Math.Round(hr, 0),
            ["SpO2"] = Math.Round(Math.Clamp(spo2, 80, 100), 0),
            ["Temperature"] = Math.Round(temp, 1),
            ["SystolicBloodPressure"] = Math.Round(sys, 0),
            ["DiastolicBloodPressure"] = Math.Round(dia, 0)
        });

    // ------------------------------------------------------------------ transport

    private object ToBody(Reading reading) => new
    {
        eventId = reading.EventId,
        deviceSerial = reading.Device,
        source = "Simulator",
        sequence = reading.Sequence,
        measuredAtUtc = reading.MeasuredAtUtc,
        values = reading.Values.Select(v => new { type = v.Key, value = v.Value, unit = UnitOf(v.Key) })
    };

    private static string UnitOf(string type) => type switch
    {
        "HeartRate" => "bpm",
        "SpO2" => "%",
        "Temperature" => "C",
        "SystolicBloodPressure" or "DiastolicBloodPressure" or "MeanArterialPressure" => "mmHg",
        "BloodGlucose" => "mg/dL",
        _ => ""
    };

    private async Task<HttpStatusCode> SendAsync(Reading reading) => await SendRawAsync(ToBody(reading));

    private async Task<HttpStatusCode> SendRawAsync(object body)
    {
        var (url, key) = _options.ViaAi != null
            ? ($"{_options.ViaAi}/ingest", _options.AiKey)
            : ($"{_options.Api}/api/measurements", _options.Key);

        if (string.IsNullOrWhiteSpace(key))
        {
            Console.WriteLine("missing key: pass --key (ingestion) or --ai-key (AI service), or set the env var");
            return HttpStatusCode.Unauthorized;
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
            request.Headers.Add("X-Api-Key", key);
            using var response = await _http.SendAsync(request);
            if (response.StatusCode is not (HttpStatusCode.Created or HttpStatusCode.OK or HttpStatusCode.Accepted
                or HttpStatusCode.BadRequest or HttpStatusCode.NotFound or HttpStatusCode.Conflict
                or (HttpStatusCode)422))
                Console.WriteLine($"  unexpected {(int)response.StatusCode}: {Truncate(await response.Content.ReadAsStringAsync())}");
            return response.StatusCode;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"  request failed ({ex.GetType().Name}) - is the API running at {url}?");
            _unexpected++;
            return HttpStatusCode.ServiceUnavailable;
        }
    }

    private static string Truncate(string text) => text.Length <= 200 ? text : text[..200] + "...";

    private void Report(Reading reading, HttpStatusCode status, TimeSpan elapsed)
    {
        if (status is not (HttpStatusCode.Created or HttpStatusCode.OK or HttpStatusCode.Accepted)) _unexpected++;
        var values = string.Join(" ", ValueNames.Select(n =>
            $"{n}={reading.Values[n].ToString("0.#", CultureInfo.InvariantCulture)}"));
        Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] {reading.Device} #{reading.Sequence,-4} " +
                          $"{(int)status} {values}  (t+{elapsed.TotalSeconds:0}s)");
    }
}
