using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Vitalink.Api.Security;
using Vitalink.Application.Common;
using Vitalink.Infrastructure.Services;

namespace Vitalink.Api.Controllers;

/// <summary>
/// Device-side acknowledgement of hardware commands (docs/04, docs/05).
/// Called by the simulator / firmware with the ingestion key, not by a user.
/// </summary>
[ApiController]
[Route("api/devices/commands")]
[AllowAnonymous]
[EnableRateLimiting("machine")]
public class HardwareCommandsController : ControllerBase
{
    private readonly HardwareCommandService _commands;
    private readonly IConfiguration _config;

    public HardwareCommandsController(HardwareCommandService commands, IConfiguration config)
    {
        _commands = commands; _config = config;
    }

    public record AckRequest(string Status, string? Detail);

    [HttpPost("{commandId:guid}/ack")]
    public async Task<IActionResult> Ack(Guid commandId, [FromBody] AckRequest req, CancellationToken ct)
    {
        ApiKeyGuard.Require(Request, _config, "Ingestion:ApiKey");
        if (req == null || string.IsNullOrWhiteSpace(req.Status))
            throw ServiceException.Validation(new Dictionary<string, string[]>
            {
                ["status"] = new[] { "status must be Received, Executed or Rejected" }
            });
        await _commands.AckAsync(commandId, req.Status, req.Detail, ct);
        return NoContent();
    }
}
