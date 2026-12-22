using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Vitalink.Application.Common;
using Vitalink.Application.DTOs;
using Vitalink.Application.Interfaces;
using Vitalink.Domain.Enums;
using Vitalink.Infrastructure.Persistence;
using Vitalink.Infrastructure.Services;

namespace Vitalink.Api.Controllers;

[ApiController]
[Route("api/patients")]
[Authorize]
public class PatientsController : ControllerBase
{
    private readonly VitalinkDbContext _db;
    private readonly IPatientAccessService _access;
    private readonly ICurrentUser _current;
    private readonly PatientService _patients;
    private readonly CareTeamService _careTeam;

    public PatientsController(VitalinkDbContext db, IPatientAccessService access, ICurrentUser current,
        PatientService patients, CareTeamService careTeam)
    {
        _db = db; _access = access; _current = current; _patients = patients; _careTeam = careTeam;
    }

    [HttpGet]
    public async Task<ActionResult<PagedResult<PatientListItem>>> List(
        [FromQuery] string? search, [FromQuery] string? riskLevel, [FromQuery] bool? hasOpenAlerts,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
    {
        if (_current.Role == nameof(Role.Patient))
            throw ServiceException.AccessDenied(); // patients use /api/auth/me and their portal endpoints

        var ids = await _access.GetAccessiblePatientIdsAsync(_current.UserId, _current.Role, ct);
        var query = _db.PatientProfiles.Include(p => p.User).Where(p => ids.Contains(p.Id) && p.User.IsActive);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            query = query.Where(p => p.User.FullName.Contains(s) || p.User.Email!.Contains(s));
        }

        var total = await query.CountAsync(ct);
        var pageItems = await query.OrderBy(p => p.User.FullName)
            .Skip((Paging.ClampPage(page) - 1) * Paging.ClampPageSize(pageSize))
            .Take(Paging.ClampPageSize(pageSize))
            .Select(p => new { p.Id, p.User.FullName, p.DateOfBirth, p.Gender })
            .ToListAsync(ct);

        var pageIds = pageItems.Select(p => p.Id).ToList();
        var latestLevels = await _db.RiskAssessments
            .Where(r => pageIds.Contains(r.PatientId))
            .GroupBy(r => r.PatientId)
            .Select(g => new { PatientId = g.Key, Level = g.OrderByDescending(r => r.AssessedAt).First().RiskLevel })
            .ToDictionaryAsync(x => x.PatientId, x => x.Level.ToString(), ct);
        var openCounts = await _db.Alerts
            .Where(a => pageIds.Contains(a.PatientId) && (a.Status == AlertStatus.Active || a.Status == AlertStatus.Acknowledged))
            .GroupBy(a => a.PatientId).Select(g => new { PatientId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.PatientId, x => x.Count, ct);
        var lastMeasurements = await _db.Measurements
            .Where(m => pageIds.Contains(m.PatientId))
            .GroupBy(m => m.PatientId).Select(g => new { PatientId = g.Key, Last = g.Max(m => m.MeasuredAt) })
            .ToDictionaryAsync(x => x.PatientId, x => x.Last, ct);
        var deviceStatuses = await _db.Devices
            .Where(d => d.PatientId.HasValue && pageIds.Contains(d.PatientId.Value))
            .GroupBy(d => d.PatientId!.Value)
            .Select(g => new { PatientId = g.Key, Status = g.Any(d => d.ConnectionStatus == ConnectionStatus.Online) ? "Online" : g.Any(d => d.ConnectionStatus == ConnectionStatus.Offline) ? "Offline" : "Unknown" })
            .ToDictionaryAsync(x => x.PatientId, x => x.Status, ct);

        var today = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var items = pageItems.Select(p => new PatientListItem(
            p.Id, p.FullName, CalcAge(p.DateOfBirth, today), p.Gender.ToString(),
            latestLevels.GetValueOrDefault(p.Id), openCounts.GetValueOrDefault(p.Id),
            deviceStatuses.GetValueOrDefault(p.Id), lastMeasurements.GetValueOrDefault(p.Id))).ToList();

        if (!string.IsNullOrWhiteSpace(riskLevel))
            items = items.Where(i => string.Equals(i.LatestRiskLevel, riskLevel, StringComparison.OrdinalIgnoreCase)).ToList();
        if (hasOpenAlerts == true)
            items = items.Where(i => i.OpenAlertsCount > 0).ToList();

        return Ok(new PagedResult<PatientListItem>(items, Paging.ClampPage(page), Paging.ClampPageSize(pageSize), total));
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<PatientDetailDto>> Detail(int id, CancellationToken ct)
    {
        var level = await _access.RequireAsync(_current.UserId, _current.Role, id, PatientAccessLevel.CaregiverRead, ct);
        var p = await _db.PatientProfiles.Include(x => x.User)
            .FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw ServiceException.NotFound("Patient");

        var canSeeMedical = level >= PatientAccessLevel.SelfRead; // Doctor/Patient only (docs/05)
        var devices = await _db.Devices.Where(d => d.PatientId == id).ToListAsync(ct);
        var doctors = await _db.DoctorPatientAssignments.Where(a => a.PatientId == id)
            .Join(_db.DoctorProfiles.Include(d => d.User), a => a.DoctorId, d => d.Id, (a, d) => new { a, d })
            .ToListAsync(ct);
        var caregivers = await _db.CaregiverPatientAssignments.Where(a => a.PatientId == id)
            .Join(_db.CaregiverProfiles.Include(c => c.User), a => a.CaregiverId, c => c.Id, (a, c) => new { a, c })
            .ToListAsync(ct);
        var contacts = await _db.EmergencyContacts.Where(e => e.PatientId == id).ToListAsync(ct);

        var team = doctors.Select(x => new CareTeamMemberDto(
                x.a.Id, x.d.Id, x.d.User.FullName, "Doctor", x.a.IsResponsible,
                x.a.EndedAt == null ? "active" : "ended", false, null))
            .Concat(caregivers.Select(x => new CareTeamMemberDto(
                x.a.Id, x.c.Id, x.c.User.FullName, "Caregiver", false,
                x.a.EndedAt != null ? "ended" : x.a.ConsentAt == null ? "pendingConsent" : "active",
                x.a.CanReceiveCriticalAlerts, x.a.Relationship)))
            .ToList();

        return Ok(new PatientDetailDto(
            p.Id, p.User.FullName, p.User.Email!, p.User.PhoneNumber,
            CalcAge(p.DateOfBirth, DateOnly.FromDateTime(DateTime.UtcNow.Date)), p.Gender.ToString(), p.DateOfBirth,
            canSeeMedical ? p.MedicalHistory : null, canSeeMedical ? p.BaselineConditions : null,
            p.User.IsActive, p.User.CreatedAt,
            devices.Select(d => new DeviceDto(d.Id, d.SerialNumber, d.DeviceType.ToString(), d.Model, d.PatientId, d.ConnectionStatus.ToString(), d.LastSeenAt)).ToList(),
            team,
            contacts.Select(e => new EmergencyContactDto(e.Id, e.FullName, e.Relationship, e.PhoneNumber)).ToList()));
    }

    [HttpPost]
    public async Task<ActionResult<CreatePatientResponse>> Create(CreatePatientRequest req, CancellationToken ct)
    {
        if (_current.Role != nameof(Role.Doctor)) throw ServiceException.AccessDenied();
        var created = await _patients.CreatePatientAsync(_current.UserId, req, ct);
        return CreatedAtAction(nameof(Detail), new { id = created.Id }, created);
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, UpdatePatientRequest req, CancellationToken ct)
    {
        await _access.RequireAsync(_current.UserId, _current.Role, id, PatientAccessLevel.DoctorWrite, ct);
        await _patients.UpdatePatientAsync(id, req, ct);
        return NoContent();
    }

    [HttpPatch("{id:int}/status")]
    public async Task<IActionResult> SetStatus(int id, SetPatientStatusRequest req, CancellationToken ct)
    {
        await _access.RequireAsync(_current.UserId, _current.Role, id, PatientAccessLevel.DoctorWrite, ct);
        await _patients.SetStatusAsync(id, req.IsActive, ct);
        return NoContent();
    }

    [HttpGet("{id:int}/emergency-contacts")]
    public async Task<ActionResult<IReadOnlyList<EmergencyContactDto>>> GetContacts(int id, CancellationToken ct)
    {
        await _access.RequireAsync(_current.UserId, _current.Role, id, PatientAccessLevel.SelfRead, ct);
        var list = await _db.EmergencyContacts.Where(e => e.PatientId == id).ToListAsync(ct);
        return Ok(list.Select(e => new EmergencyContactDto(e.Id, e.FullName, e.Relationship, e.PhoneNumber)).ToList());
    }

    [HttpPost("{id:int}/emergency-contacts")]
    public async Task<ActionResult<EmergencyContactDto>> AddContact(int id, UpsertEmergencyContactRequest req, CancellationToken ct)
    {
        await _access.RequireAsync(_current.UserId, _current.Role, id, PatientAccessLevel.SelfRead, ct);
        var e = _db.EmergencyContacts.Add(new Domain.Entities.EmergencyContact
        { PatientId = id, FullName = req.FullName.Trim(), Relationship = req.Relationship.Trim(), PhoneNumber = req.PhoneNumber.Trim(), CreatedAt = DateTime.UtcNow });
        await _db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(GetContacts), new { id }, new EmergencyContactDto(e.Entity.Id, e.Entity.FullName, e.Entity.Relationship, e.Entity.PhoneNumber));
    }

    [HttpPut("{id:int}/emergency-contacts/{contactId:int}")]
    public async Task<IActionResult> UpdateContact(int id, int contactId, UpsertEmergencyContactRequest req, CancellationToken ct)
    {
        await _access.RequireAsync(_current.UserId, _current.Role, id, PatientAccessLevel.SelfRead, ct);
        var e = await _db.EmergencyContacts.FirstOrDefaultAsync(x => x.Id == contactId && x.PatientId == id, ct)
            ?? throw ServiceException.NotFound("Contact");
        e.FullName = req.FullName.Trim(); e.Relationship = req.Relationship.Trim(); e.PhoneNumber = req.PhoneNumber.Trim();
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpDelete("{id:int}/emergency-contacts/{contactId:int}")]
    public async Task<IActionResult> DeleteContact(int id, int contactId, CancellationToken ct)
    {
        await _access.RequireAsync(_current.UserId, _current.Role, id, PatientAccessLevel.SelfRead, ct);
        var e = await _db.EmergencyContacts.FirstOrDefaultAsync(x => x.Id == contactId && x.PatientId == id, ct)
            ?? throw ServiceException.NotFound("Contact");
        _db.EmergencyContacts.Remove(e); // contact info, not health data: deletion is allowed
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpGet("{id:int}/care-team")]
    public async Task<ActionResult<IReadOnlyList<CareTeamMemberDto>>> GetCareTeam(int id, CancellationToken ct)
    {
        // same data as Detail's team section, kept as its own endpoint per docs/05
        var detail = await Detail(id, ct);
        return Ok(detail.Value!.CareTeam);
    }

    [HttpPost("{id:int}/doctors")]
    public async Task<IActionResult> AddDoctor(int id, AddDoctorRequest req, CancellationToken ct)
    {
        await _access.RequireAsync(_current.UserId, _current.Role, id, PatientAccessLevel.DoctorWrite, ct);
        var assignmentId = await _careTeam.AddDoctorAsync(id, req.DoctorId, req.IsResponsible, ct);
        return CreatedAtAction(nameof(GetCareTeam), new { id }, new { assignmentId });
    }

    [HttpDelete("{id:int}/doctors/{assignmentId:int}")]
    public async Task<IActionResult> EndDoctor(int id, int assignmentId, CancellationToken ct)
    {
        await _access.RequireAsync(_current.UserId, _current.Role, id, PatientAccessLevel.DoctorWrite, ct);
        await _careTeam.EndDoctorAssignmentAsync(id, assignmentId, ct);
        return NoContent();
    }

    [HttpPost("{id:int}/caregivers")]
    public async Task<IActionResult> LinkCaregiver(int id, LinkCaregiverRequest req, CancellationToken ct)
    {
        // Doctor (assigned) or the patient themselves may link a caregiver.
        var level = await _access.RequireAsync(_current.UserId, _current.Role, id, PatientAccessLevel.CaregiverRead, ct);
        if (level == PatientAccessLevel.CaregiverRead) throw ServiceException.AccessDenied();
        var assignmentId = await _careTeam.LinkCaregiverAsync(id, req.CaregiverEmail, req.Relationship.Trim(), req.CanReceiveCriticalAlerts, ct);
        return CreatedAtAction(nameof(GetCareTeam), new { id }, new { assignmentId });
    }

    private static int CalcAge(DateOnly dob, DateOnly today)
    {
        var age = today.Year - dob.Year;
        if (dob > today.AddYears(-age)) age--;
        return age;
    }
}
