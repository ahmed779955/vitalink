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
[Route("api/devices")]
[Authorize]
public class DevicesController : ControllerBase
{
    private readonly VitalinkDbContext _db;
    private readonly DeviceService _devices;
    private readonly IPatientAccessService _access;
    private readonly ICurrentUser _current;

    public DevicesController(VitalinkDbContext db, DeviceService devices, IPatientAccessService access, ICurrentUser current)
    {
        _db = db; _devices = devices; _access = access; _current = current;
    }

    private void RequireDoctor()
    {
        if (_current.Role != nameof(Role.Doctor)) throw ServiceException.AccessDenied();
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<DeviceDto>>> List([FromQuery] int? patientId, CancellationToken ct)
    {
        RequireDoctor();
        var ids = await _access.GetAccessiblePatientIdsAsync(_current.UserId, _current.Role, ct);
        var query = _db.Devices.Where(d => d.PatientId == null || ids.Contains(d.PatientId.Value));
        if (patientId.HasValue) query = query.Where(d => d.PatientId == patientId.Value);
        var list = await query.OrderBy(d => d.SerialNumber).ToListAsync(ct);
        return Ok(list.Select(ToDto).ToList());
    }

    [HttpPost]
    public async Task<ActionResult<DeviceDto>> Create(CreateDeviceRequest req, CancellationToken ct)
    {
        RequireDoctor();
        if (req.PatientId.HasValue)
            await _access.RequireAsync(_current.UserId, _current.Role, req.PatientId.Value, PatientAccessLevel.DoctorWrite, ct);
        var device = await _devices.CreateAsync(req, ct);
        return CreatedAtAction(nameof(List), new { patientId = device.PatientId }, ToDto(device));
    }

    [HttpPatch("{id:int}")]
    public async Task<IActionResult> Update(int id, UpdateDeviceRequest req, CancellationToken ct)
    {
        RequireDoctor();
        var device = await _db.Devices.FindAsync(new object?[] { id }, ct) ?? throw ServiceException.NotFound("Device");
        if (device.PatientId.HasValue)
            await _access.RequireAsync(_current.UserId, _current.Role, device.PatientId.Value, PatientAccessLevel.DoctorWrite, ct);
        device.Model = req.Model ?? device.Model;
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPatch("{id:int}/assignment")]
    public async Task<IActionResult> Assign(int id, AssignDeviceRequest req, CancellationToken ct)
    {
        RequireDoctor();
        var device = await _db.Devices.FindAsync(new object?[] { id }, ct) ?? throw ServiceException.NotFound("Device");
        if (device.PatientId.HasValue)
            await _access.RequireAsync(_current.UserId, _current.Role, device.PatientId.Value, PatientAccessLevel.DoctorWrite, ct);
        if (req.PatientId.HasValue)
            await _access.RequireAsync(_current.UserId, _current.Role, req.PatientId.Value, PatientAccessLevel.DoctorWrite, ct);
        await _devices.AssignAsync(id, req.PatientId, ct);
        return NoContent();
    }

    [HttpGet("{id:int}/commands")]
    public async Task<IActionResult> Commands(int id, CancellationToken ct)
    {
        RequireDoctor();
        var device = await _db.Devices.FindAsync(new object?[] { id }, ct) ?? throw ServiceException.NotFound("Device");
        if (device.PatientId.HasValue)
            await _access.RequireAsync(_current.UserId, _current.Role, device.PatientId.Value, PatientAccessLevel.CaregiverRead, ct);
        var commands = await _db.HardwareCommands.Where(c => c.DeviceId == id)
            .OrderByDescending(c => c.CreatedAt)
            .Select(c => new
            {
                c.CommandId, c.AlertId, commandType = c.CommandType.ToString(), status = c.Status.ToString(),
                c.CreatedAt, c.ExpiresAt, c.AttemptCount, c.CompletedAt, c.StatusDetail
            }).ToListAsync(ct);
        return Ok(commands);
    }

    private static DeviceDto ToDto(Domain.Entities.Device d) =>
        new(d.Id, d.SerialNumber, d.DeviceType.ToString(), d.Model, d.PatientId, d.ConnectionStatus.ToString(), d.LastSeenAt);
}
