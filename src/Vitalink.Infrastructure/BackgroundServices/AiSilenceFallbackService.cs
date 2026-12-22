using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Vitalink.Application.Alerts;
using Vitalink.Domain.Enums;
using Vitalink.Infrastructure.Persistence;

namespace Vitalink.Infrastructure.BackgroundServices;

/// <summary>
/// The AI-silence fallback (docs/09, `AlertPolicy:AiSilenceFallbackSeconds`). In AiPrimary mode the
/// built-in rules are informational - unless the AI service never answers for a reading. Then the
/// backend runs that reading's rule findings through the alert engine and marks the alert
/// `RuleFallback`, so the UI can say honestly that the AI was unavailable.
/// Set the value to 0 to disable the fallback.
/// </summary>
public class AiSilenceFallbackService : BackgroundService
{
    private static readonly TimeSpan Period = TimeSpan.FromSeconds(15);

    private readonly IServiceScopeFactory _scopes;
    private readonly AlertPolicyOptions _options;
    private readonly TimeProvider _time;
    private readonly ILogger<AiSilenceFallbackService> _logger;

    public AiSilenceFallbackService(IServiceScopeFactory scopes, IOptions<AlertPolicyOptions> options,
        TimeProvider time, ILogger<AiSilenceFallbackService> logger)
    {
        _scopes = scopes; _options = options.Value; _time = time; _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_options.AiSilenceFallbackSeconds <= 0 || _options.Mode != AlertPolicyMode.AiPrimary) return;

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
                _logger.LogWarning("AI silence sweep failed: {Reason}", ex.GetType().Name);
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
        var cutoff = now.AddSeconds(-_options.AiSilenceFallbackSeconds);
        var window = now.AddMinutes(-15); // bounded: only recent readings are worth a fallback

        var orphanedRuleAssessments = await db.RiskAssessments.AsNoTracking()
            .Where(r => r.Source == AssessmentSource.RuleBased
                        && !r.IsReanalysis && !r.QualityFlag
                        && r.AssessedAt <= cutoff && r.AssessedAt >= window
                        && !db.RiskAssessments.Any(ai => ai.MeasurementId == r.MeasurementId
                                                         && ai.Source == AssessmentSource.AiModel)
                        && !db.Alerts.Any(a => a.TriggerAssessmentId == r.Id || a.LastAssessmentId == r.Id))
            .OrderBy(r => r.AssessedAt)
            .Take(200)
            .ToListAsync(ct);

        if (orphanedRuleAssessments.Count == 0) return;

        foreach (var assessment in orphanedRuleAssessments)
            await alerts.ProcessAssessmentAsync(assessment, ct, Domain.Entities.AlertTriggerKind.RuleFallback);

        await db.SaveChangesAsync(ct);
        _logger.LogInformation("AI silence fallback evaluated {Count} reading(s)", orphanedRuleAssessments.Count);
    }
}
