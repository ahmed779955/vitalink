using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vitalink.Application.Common;
using Vitalink.Application.Dashboard;
using Vitalink.Domain.Enums;
using Vitalink.Infrastructure.Services;

namespace Vitalink.Api.Controllers;

/// <summary>Doctor dashboard (docs/05): counts, risk distribution and the latest alerts.</summary>
[ApiController]
[Route("api/dashboard")]
[Authorize]
public class DashboardController : ControllerBase
{
    private readonly DashboardService _dashboard;
    private readonly ICurrentUser _current;

    public DashboardController(DashboardService dashboard, ICurrentUser current)
    {
        _dashboard = dashboard; _current = current;
    }

    [HttpGet("summary")]
    public async Task<ActionResult<DashboardSummaryDto>> Summary(CancellationToken ct)
    {
        if (_current.Role != nameof(Role.Doctor)) throw ServiceException.AccessDenied();
        return Ok(await _dashboard.SummaryAsync(_current.UserId, _current.Role, ct));
    }
}
