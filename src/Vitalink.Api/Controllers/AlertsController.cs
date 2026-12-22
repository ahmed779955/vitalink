using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vitalink.Application.Alerts;
using Vitalink.Application.Common;
using Vitalink.Application.DTOs;
using Vitalink.Infrastructure.Services;

namespace Vitalink.Api.Controllers;

/// <summary>Alerts center + bell (docs/05). The backend owns the lifecycle; recipients act on it here.</summary>
[ApiController]
[Route("api/alerts")]
[Authorize]
public class AlertsController : ControllerBase
{
    private readonly AlertQueryService _alerts;
    private readonly ICurrentUser _current;

    public AlertsController(AlertQueryService alerts, ICurrentUser current)
    {
        _alerts = alerts; _current = current;
    }

    [HttpGet]
    public async Task<ActionResult<PagedResult<AlertListItemDto>>> List(
        [FromQuery] string? status, [FromQuery] string? severity, [FromQuery] int? patientId,
        [FromQuery] DateTime? from, [FromQuery] DateTime? to,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
    {
        var filter = new AlertListFilter(status, severity, patientId, from, to, page, pageSize);
        return Ok(await _alerts.ListAsync(_current.UserId, _current.Role, filter, ct));
    }

    [HttpGet("unread-count")]
    public async Task<ActionResult<UnreadCountDto>> UnreadCount(CancellationToken ct) =>
        Ok(await _alerts.UnreadCountAsync(_current.UserId, _current.Role, ct));

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<AlertDetailDto>> Detail(Guid id, CancellationToken ct) =>
        Ok(await _alerts.DetailAsync(id, _current.UserId, _current.Role, ct));

    [HttpPost("{id:guid}/read")]
    public async Task<IActionResult> Read(Guid id, CancellationToken ct)
    {
        await _alerts.ReadAsync(id, _current.UserId, _current.Role, ct);
        return NoContent();
    }

    [HttpPost("{id:guid}/acknowledge")]
    public async Task<IActionResult> Acknowledge(Guid id, CancellationToken ct)
    {
        await _alerts.AcknowledgeAsync(id, _current.UserId, _current.Role, ct);
        return NoContent();
    }

    [HttpPost("{id:guid}/resolve")]
    public async Task<IActionResult> Resolve(Guid id, CancellationToken ct)
    {
        await _alerts.ResolveAsync(id, _current.UserId, _current.Role, ct);
        return NoContent();
    }
}
