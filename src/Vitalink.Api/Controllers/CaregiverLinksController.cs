using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Vitalink.Application.Common;
using Vitalink.Domain.Enums;
using Vitalink.Infrastructure.Persistence;
using Vitalink.Infrastructure.Services;

namespace Vitalink.Api.Controllers;

[ApiController]
[Route("api/caregiver-links")]
[Authorize]
public class CaregiverLinksController : ControllerBase
{
    private readonly CareTeamService _careTeam;
    private readonly VitalinkDbContext _db;
    private readonly ICurrentUser _current;

    public CaregiverLinksController(CareTeamService careTeam, VitalinkDbContext db, ICurrentUser current)
    {
        _careTeam = careTeam; _db = db; _current = current;
    }

    /// <summary>The patient grants consent. Never the caregiver (ERD v2 section 2).</summary>
    [HttpPost("{assignmentId:int}/consent")]
    public async Task<IActionResult> Consent(int assignmentId, CancellationToken ct)
    {
        if (_current.Role != nameof(Role.Patient)) throw ServiceException.AccessDenied();
        await _careTeam.GrantConsentAsync(assignmentId, _current.UserId, ct);
        return NoContent();
    }

    /// <summary>Patient or an assigned doctor ends the link.</summary>
    [HttpPost("{assignmentId:int}/revoke")]
    public async Task<IActionResult> Revoke(int assignmentId, CancellationToken ct)
    {
        var a = await _db.CaregiverPatientAssignments.FirstOrDefaultAsync(x => x.Id == assignmentId && x.EndedAt == null, ct)
            ?? throw ServiceException.NotFound("Caregiver link");
        var allowed = _current.Role switch
        {
            nameof(Role.Patient) => a.PatientId == _current.UserId,
            nameof(Role.Doctor) => await _db.DoctorPatientAssignments.AnyAsync(
                x => x.PatientId == a.PatientId && x.DoctorId == _current.UserId && x.EndedAt == null, ct),
            _ => false
        };
        if (!allowed) throw ServiceException.AccessDenied();
        await _careTeam.RevokeCaregiverAsync(assignmentId, ct);
        return NoContent();
    }
}
