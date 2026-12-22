using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Vitalink.Api.Security;
using Microsoft.EntityFrameworkCore;
using Vitalink.Application.Common;
using Vitalink.Application.DTOs;
using Vitalink.Application.Interfaces;
using Vitalink.Application.Measurements;
using Vitalink.Infrastructure.Persistence;
using Vitalink.Infrastructure.Services;

namespace Vitalink.Api.Controllers;

/// <summary>
/// Measurements: device ingestion (API key, machine rate limit) + patient-scoped reads (JWT, access matrix).
/// PatientId on ingestion ALWAYS comes from the device serial, never from the request body.
/// </summary>
[ApiController]
[Authorize]
public class MeasurementsController : ControllerBase
{
    /// <summary>Hard cap on rows pulled for one series request (a 24h window is a few thousand at most).</summary>
    private const int MaxSeriesRows = 20000;

    private readonly VitalinkDbContext _db;
    private readonly IPatientAccessService _access;
    private readonly ICurrentUser _current;
    private readonly IngestionService _ingestion;
    private readonly IConfiguration _config;

    public MeasurementsController(VitalinkDbContext db, IPatientAccessService access, ICurrentUser current,
        IngestionService ingestion, IConfiguration config)
    {
        _db = db; _access = access; _current = current; _ingestion = ingestion; _config = config;
    }

    // ---------------------------------------------------------------- reference data

    [HttpGet("/api/measurement-types")]
    public async Task<ActionResult<IReadOnlyList<MeasurementTypeDto>>> Types(CancellationToken ct)
    {
        var types = await _db.MeasurementTypes.AsNoTracking().OrderBy(t => t.Id).ToListAsync(ct);
        return Ok(types.Select(t => new MeasurementTypeDto(t.Code, t.DisplayName, t.Unit)).ToList());
    }

    // ---------------------------------------------------------------- reads

    [HttpGet("/api/patients/{patientId:int}/measurements")]
    public async Task<ActionResult<PagedResult<MeasurementListItem>>> List(int patientId,
        [FromQuery] DateTime? from, [FromQuery] DateTime? to,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
    {
        await _access.RequireAsync(_current.UserId, _current.Role, patientId, PatientAccessLevel.CaregiverRead, ct);

        page = Paging.ClampPage(page);
        pageSize = Paging.ClampPageSize(pageSize);

        var query = _db.Measurements.AsNoTracking().Where(m => m.PatientId == patientId);
        if (from.HasValue) query = query.Where(m => m.MeasuredAt >= from.Value);
        if (to.HasValue) query = query.Where(m => m.MeasuredAt <= to.Value);

        var total = await query.CountAsync(ct);
        var rows = await query
            .OrderByDescending(m => m.MeasuredAt).ThenByDescending(m => m.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(m => new
            {
                m.Id,
                m.MeasuredAt,
                m.Source,
                Values = m.Values.Select(v => new { v.MeasurementTypeId, v.Value }).ToList()
            })
            .ToListAsync(ct);

        var types = await TypeLookupAsync(ct);
        var ids = rows.Select(r => r.Id).ToList();

        // Latest assessment per measurement. AiModel sorts before RuleBased on the string enum,
        // so a tie on AssessedAt prefers the AI verdict (that is the alerting source in AiPrimary mode).
        var assessments = await _db.RiskAssessments.AsNoTracking()
            .Where(r => ids.Contains(r.MeasurementId))
            .OrderByDescending(r => r.AssessedAt).ThenBy(r => r.Source)
            .Select(r => new { r.MeasurementId, r.RiskLevel })
            .ToListAsync(ct);
        var riskByMeasurement = assessments
            .GroupBy(a => a.MeasurementId)
            .ToDictionary(g => g.Key, g => g.First().RiskLevel.ToString());

        var items = rows.Select(r => new MeasurementListItem(
            r.Id, r.MeasuredAt, r.Source.ToString(),
            r.Values.OrderBy(v => v.MeasurementTypeId)
                .Select(v => ToDto(types, v.MeasurementTypeId, v.Value)).ToList(),
            riskByMeasurement.GetValueOrDefault(r.Id))).ToList();

        return Ok(new PagedResult<MeasurementListItem>(items, page, pageSize, total));
    }

    [HttpGet("/api/patients/{patientId:int}/measurements/latest")]
    public async Task<ActionResult<LatestValuesDto>> Latest(int patientId, CancellationToken ct)
    {
        await _access.RequireAsync(_current.UserId, _current.Role, patientId, PatientAccessLevel.CaregiverRead, ct);

        // Newest reading per type (two small queries; never pulls the whole history).
        var newest = await (from m in _db.Measurements
                            join v in _db.MeasurementValues on m.Id equals v.MeasurementId
                            where m.PatientId == patientId
                            group m.MeasuredAt by v.MeasurementTypeId into g
                            select new { TypeId = g.Key, MeasuredAt = g.Max() })
                           .ToListAsync(ct);

        if (newest.Count == 0)
            return Ok(new LatestValuesDto(null, null, Array.Empty<MeasurementValueDto>()));

        var times = newest.Select(n => n.MeasuredAt).Distinct().ToList();
        var candidates = await (from m in _db.Measurements
                                join v in _db.MeasurementValues on m.Id equals v.MeasurementId
                                where m.PatientId == patientId && times.Contains(m.MeasuredAt)
                                select new { v.MeasurementTypeId, m.MeasuredAt, v.Value })
                               .ToListAsync(ct);

        var types = await TypeLookupAsync(ct);
        var values = new List<MeasurementValueDto>();
        foreach (var n in newest.OrderBy(n => n.TypeId))
        {
            var hit = candidates
                .Where(c => c.MeasurementTypeId == n.TypeId && c.MeasuredAt == n.MeasuredAt)
                .OrderByDescending(c => c.Value)
                .FirstOrDefault();
            if (hit != null) values.Add(ToDto(types, hit.MeasurementTypeId, hit.Value));
        }

        var latestAt = newest.Max(n => n.MeasuredAt);
        var risk = await _db.RiskAssessments.AsNoTracking()
            .Where(r => r.PatientId == patientId)
            .OrderByDescending(r => r.AssessedAt).ThenBy(r => r.Source)
            .Select(r => r.RiskLevel)
            .FirstOrDefaultAsync(ct);

        var hasAny = await _db.RiskAssessments.AsNoTracking().AnyAsync(r => r.PatientId == patientId, ct);
        return Ok(new LatestValuesDto(latestAt, hasAny ? risk.ToString() : null, values));
    }

    [HttpGet("/api/patients/{patientId:int}/series")]
    public async Task<ActionResult<IReadOnlyList<SeriesDto>>> Series(int patientId,
        [FromQuery] string? types, [FromQuery] DateTime? from, [FromQuery] DateTime? to,
        [FromQuery] int maxPoints = 300, CancellationToken ct = default)
    {
        await _access.RequireAsync(_current.UserId, _current.Role, patientId, PatientAccessLevel.CaregiverRead, ct);

        var now = DateTime.UtcNow;
        var toUtc = (to ?? now).ToUniversalTime();
        var fromUtc = (from ?? toUtc.AddHours(-24)).ToUniversalTime();
        if (fromUtc >= toUtc)
            throw new ServiceException(400, "INVALID_RANGE", "'from' must be before 'to'");
        if (toUtc - fromUtc > TimeSpan.FromDays(90))
            throw new ServiceException(400, "INVALID_RANGE", "range must not exceed 90 days");

        maxPoints = maxPoints is < 10 ? 10 : Math.Min(maxPoints, 2000);

        var typeRows = await _db.MeasurementTypes.AsNoTracking().ToListAsync(ct);
        var requested = (types ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var selected = requested.Count == 0
            ? typeRows
            : typeRows.Where(t => requested.Contains(t.Code)).ToList();
        if (requested.Count > 0 && selected.Count != requested.Count)
            throw new ServiceException(400, "UNKNOWN_MEASUREMENT_TYPE", "Unknown measurement type in 'types'");

        var selectedIds = selected.Select(t => t.Id).ToList();
        if (selectedIds.Count == 0) return Ok(Array.Empty<SeriesDto>());

        var rows = await (from m in _db.Measurements
                          join v in _db.MeasurementValues on m.Id equals v.MeasurementId
                          where m.PatientId == patientId && m.MeasuredAt >= fromUtc && m.MeasuredAt <= toUtc
                                && selectedIds.Contains(v.MeasurementTypeId)
                          orderby m.MeasuredAt
                          select new { v.MeasurementTypeId, m.MeasuredAt, v.Value })
                         .Take(MaxSeriesRows)
                         .ToListAsync(ct);

        // Bucket-average downsampling (docs/05): one point per bucket per type.
        var bucketSeconds = Math.Max(1, (long)((toUtc - fromUtc).TotalSeconds / maxPoints));
        var result = new List<SeriesDto>();
        foreach (var type in selected)
        {
            var points = rows.Where(r => r.MeasurementTypeId == type.Id)
                .GroupBy(r => (long)((r.MeasuredAt - fromUtc).TotalSeconds / bucketSeconds))
                .OrderBy(g => g.Key)
                .Select(g => new SeriesPoint(fromUtc.AddSeconds(g.Key * bucketSeconds),
                    Math.Round(g.Average(x => x.Value), 3)))
                .ToList();
            result.Add(new SeriesDto(type.Code, type.Unit, points));
        }
        return Ok(result);
    }

    // ---------------------------------------------------------------- ingestion

    [HttpPost("/api/measurements")]
    [AllowAnonymous]
    [EnableRateLimiting("machine")]
    public async Task<IActionResult> Ingest([FromBody] IngestMeasurementRequest req, CancellationToken ct)
    {
        ApiKeyGuard.Require(Request, _config, "Ingestion:ApiKey");
        var (outcome, _) = await _ingestion.IngestAsync(req, ct);
        var body = new IngestResponse(outcome.MeasurementId, req.EventId, outcome.Duplicate,
            outcome.RiskLevel?.ToString(), outcome.AlertId);
        return outcome.Duplicate
            ? Ok(body)                                   // identical retry: no side effects
            : StatusCode(StatusCodes.Status201Created, body);
    }

    private async Task<Dictionary<int, Domain.Entities.MeasurementType>> TypeLookupAsync(CancellationToken ct) =>
        await _db.MeasurementTypes.AsNoTracking().ToDictionaryAsync(t => t.Id, ct);

    private static MeasurementValueDto ToDto(Dictionary<int, Domain.Entities.MeasurementType> types, int typeId, decimal value) =>
        types.TryGetValue(typeId, out var t)
            ? new MeasurementValueDto(t.Code, value, t.Unit)
            : new MeasurementValueDto($"Type{typeId}", value, "");
}
