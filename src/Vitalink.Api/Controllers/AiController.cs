using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Vitalink.Api.Security;
using Vitalink.Application.Ai;
using Vitalink.Infrastructure.Services;

namespace Vitalink.Api.Controllers;

/// <summary>
/// The AI service's entry point (docs/09). Machine-authenticated with Ai:ApiKey.
/// The AI never creates alerts: it posts a verdict, and the backend's alert engine decides.
/// </summary>
[ApiController]
[Route("api/ai")]
[AllowAnonymous]
[EnableRateLimiting("machine")]
public class AiController : ControllerBase
{
    private readonly AiAssessmentService _ai;
    private readonly IConfiguration _config;

    public AiController(AiAssessmentService ai, IConfiguration config)
    {
        _ai = ai; _config = config;
    }

    [HttpPost("assessments")]
    public async Task<IActionResult> Post([FromBody] AiAssessmentRequest req, CancellationToken ct)
    {
        ApiKeyGuard.Require(Request, _config, "Ai:ApiKey");
        var (response, created) = await _ai.HandleAsync(req, ct);
        return created ? StatusCode(StatusCodes.Status201Created, response) : Ok(response);
    }
}
