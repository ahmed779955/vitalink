using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Vitalink.Application.Alerts;
using Vitalink.Domain.Enums;
using Vitalink.Infrastructure.Persistence;

namespace Vitalink.Infrastructure.BackgroundServices;

public class DeviceMonitorOptions
{
    public const string SectionName = "Devices";
    public int OfflineAfterSeconds { get; set; } = 60;
    public bool MonitorEnabled { get; set; } = true;
}

/// <summary>
/// Marks devices Offline when their last heartbeat is older than Devices:OfflineAfterSeconds and
/// raises ONE `DEVICE_OFFLINE` alert (Warning) for a patient who was sending data. Data resuming
/// flips the device Online and auto-closes that alert (see IngestionService).
/// </summary>
public class DeviceConnectivityService : BackgroundService
{
    private static readonly TimeSpan Period = TimeSpan.FromSeconds(15);

    private readonly IServiceScopeFactory _scopes;
    private readonly DeviceMonitorOptions _options;
    private readonly TimeProvider _time;
    private readonly ILogger<DeviceConnectivityService> _logger;

    public DeviceConnectivityService(IServiceScopeFactory scopes, IOptions<DeviceMonitorOptions> options,
        TimeProvider time, ILogger<DeviceConnectivityService> logger)
    {
        _scopes = scopes; _options = options.Value; _time = time; _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.MonitorEnabled) return;

        using var timer = new PeriodicTimer(Period);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await SweepAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogWarning("Device connectivity sweep failed: {Reason}", ex.GetType().Name);
            }

            try
            {
                await timer.WaitForNextTickAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task SweepAsync(CancellationToken ct)
    {
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VitalinkDbContext>();
        var alerts = scope.ServiceProvider.GetRequiredService<AlertService>();

        var now = _time.GetUtcNow().UtcDateTime;
        var cutoff = now.AddSeconds(-_options.OfflineAfterSeconds);

        var stale = await db.Devices
            .Where(d => d.PatientId != null && d.LastSeenAt != null && d.LastSeenAt < cutoff
                        && d.ConnectionStatus != ConnectionStatus.Offline)
            .ToListAsync(ct);

        foreach (var device in stale)
        {
            device.ConnectionStatus = ConnectionStatus.Offline;
            await alerts.ProcessDeviceOfflineAsync(device.PatientId!.Value, ct);
            _logger.LogInformation("Device {DeviceId} marked offline", device.Id);
        }

        if (stale.Count > 0) await db.SaveChangesAsync(ct);
    }
}
