using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Vitalink.Domain.Enums;
using Vitalink.Infrastructure.Persistence;

namespace Vitalink.Infrastructure.BackgroundServices;

/// <summary>
/// Expires hardware commands that were never acknowledged by a device (docs/04). Before the MQTT
/// phase nothing publishes commands, so without this sweep they would sit Pending forever and the
/// UI would claim something is still in flight. Only the expiry path is automated here: nothing
/// ever sets DeviceExecuted except a real device ack.
/// </summary>
public class HardwareCommandExpiryService : BackgroundService
{
    private static readonly TimeSpan Period = TimeSpan.FromSeconds(15);

    private readonly IServiceScopeFactory _scopes;
    private readonly TimeProvider _time;
    private readonly ILogger<HardwareCommandExpiryService> _logger;

    public HardwareCommandExpiryService(IServiceScopeFactory scopes, TimeProvider time,
        ILogger<HardwareCommandExpiryService> logger)
    {
        _scopes = scopes; _time = time; _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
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
                _logger.LogWarning("Command expiry sweep failed: {Reason}", ex.GetType().Name);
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

        var now = _time.GetUtcNow().UtcDateTime;
        var expired = await db.HardwareCommands
            .Where(c => c.ExpiresAt < now &&
                        (c.Status == HardwareCommandStatus.Pending ||
                         c.Status == HardwareCommandStatus.Published ||
                         c.Status == HardwareCommandStatus.DeviceReceived))
            .ToListAsync(ct);

        foreach (var command in expired)
        {
            command.Status = HardwareCommandStatus.Expired;
            command.CompletedAt = now;
            command.StatusDetail = "expired before the device acknowledged it";
        }

        if (expired.Count > 0)
        {
            await db.SaveChangesAsync(ct);
            _logger.LogInformation("Expired {Count} hardware command(s)", expired.Count);
        }
    }
}
