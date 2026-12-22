using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Vitalink.Application.Common;
using Vitalink.Application.DTOs;
using Vitalink.Domain.Enums;
using Vitalink.Infrastructure.Persistence;

namespace Vitalink.Api.Controllers;

[ApiController]
[Route("api/doctors")]
[Authorize]
public class DoctorsController : ControllerBase
{
    private readonly VitalinkDbContext _db;
    private readonly ICurrentUser _current;

    public DoctorsController(VitalinkDbContext db, ICurrentUser current) { _db = db; _current = current; }

    /// <summary>Doctor directory for the assignment pickers (docs/05: Doctor role only).</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<DoctorListItem>>> List(CancellationToken ct)
    {
        if (_current.Role != nameof(Role.Doctor)) throw ServiceException.AccessDenied();
        var doctors = await _db.DoctorProfiles.Include(d => d.User)
            .Where(d => d.User.IsActive)
            .Select(d => new DoctorListItem(d.Id, d.User.FullName, d.User.Email!, d.Specialty))
            .ToListAsync(ct);
        return Ok(doctors);
    }
}
