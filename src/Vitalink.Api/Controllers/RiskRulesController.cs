using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Vitalink.Application.Risk;

namespace Vitalink.Api.Controllers;

/// <summary>
/// Exposes the demonstration risk rules so the UI can show which thresholds are in use.
/// `reviewStatus` is `UNREVIEWED_DEMO`: these are placeholder values, not medical thresholds,
/// and the frontend must display that notice next to them.
/// </summary>
[ApiController]
[Route("api/config/risk-rules")]
[Authorize]
public class RiskRulesController : ControllerBase
{
    private readonly RiskRulesOptions _options;

    public RiskRulesController(IOptions<RiskRulesOptions> options) => _options = options.Value;

    [HttpGet]
    [HttpGet("/api/risk-rules")] // short alias
    public ActionResult<object> Get() => Ok(new
    {
        reviewStatus = _options.ReviewStatus,
        rules = _options.Rules.Select(r => new
        {
            r.Code, r.Type,
            warningBelow = r.WarningBelow, warningAbove = r.WarningAbove,
            criticalBelow = r.CriticalBelow, criticalAbove = r.CriticalAbove
        })
    });
}
