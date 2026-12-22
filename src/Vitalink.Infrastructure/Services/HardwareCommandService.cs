using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Vitalink.Application.Common;
using Vitalink.Domain.Enums;
using Vitalink.Infrastructure.Persistence;

namespace Vitalink.Infrastructure.Services;

/// <summary>
/// Device acknowledgement of a hardware command (docs/04). Only valid transitions are accepted,
/// and `DeviceExecuted` is set ONLY from a device ack - delivery never proves execution.
/// Pending -> Published -> DeviceReceived -> DeviceExecuted, with Rejected/Failed/Expired as failures.
/// </summary>
public class HardwareCommandService
{
    private readonly VitalinkDbContext _db;
    private readonly TimeProvider _time;
    private readonly ILogger<HardwareCommandService> _logger;

    public HardwareCommandService(VitalinkDbContext db, TimeProvider time, ILogger<HardwareCommandService> logger)
    {
        _db = db; _time = time; _logger = logger;
    }

    /// <summary>Applies an ack. Idempotent for repeated identical acks; anything else is 409.</summary>
    public async Task AckAsync(Guid commandId, string status, string? detail, CancellationToken ct)
    {
        var command = await _db.HardwareCommands.FirstOrDefaultAsync(c => c.CommandId == commandId, ct)
            ?? throw new ServiceException(404, "COMMAND_NOT_FOUND", "Unknown commandId");

        var now = _time.GetUtcNow().UtcDateTime;
        var ack = (status ?? "").Trim();

        if (ack.Equals("Received", StringComparison.OrdinalIgnoreCase))
        {
            if (command.Status is HardwareCommandStatus.Pending or HardwareCommandStatus.Published)
            {
                command.Status = HardwareCommandStatus.DeviceReceived;
                command.AttemptCount++;
                command.StatusDetail = detail;
                await _db.SaveChangesAsync(ct);
                return;
            }
            if (command.Status == HardwareCommandStatus.DeviceReceived) return; // repeated ack: no-op
            throw InvalidTransition(command, ack);
        }

        if (ack.Equals("Executed", StringComparison.OrdinalIgnoreCase))
        {
            if (command.Status == HardwareCommandStatus.DeviceReceived)
            {
                command.Status = HardwareCommandStatus.DeviceExecuted;
                command.CompletedAt = now;
                command.StatusDetail = detail;
                await _db.SaveChangesAsync(ct);
                _logger.LogInformation("Command {CommandId} executed by the device", commandId);
                return;
            }
            if (command.Status == HardwareCommandStatus.DeviceExecuted) return; // repeated ack: no-op
            throw InvalidTransition(command, ack);
        }

        if (ack.Equals("Rejected", StringComparison.OrdinalIgnoreCase))
        {
            if (command.Status is HardwareCommandStatus.Pending or HardwareCommandStatus.Published
                or HardwareCommandStatus.DeviceReceived)
            {
                command.Status = HardwareCommandStatus.Rejected;
                command.CompletedAt = now;
                command.StatusDetail = detail;
                await _db.SaveChangesAsync(ct);
                return;
            }
            throw InvalidTransition(command, ack);
        }

        throw ServiceException.Validation(new Dictionary<string, string[]>
        {
            ["status"] = new[] { "status must be Received, Executed or Rejected" }
        });
    }

    private static ServiceException InvalidTransition(Domain.Entities.HardwareCommand command, string ack) =>
        new(409, "INVALID_STATE_TRANSITION",
            $"cannot move a {command.Status} command to {ack}");
}
