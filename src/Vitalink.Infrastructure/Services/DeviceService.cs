using Microsoft.EntityFrameworkCore;
using Vitalink.Application.Common;
using Vitalink.Application.DTOs;
using Vitalink.Domain.Entities;
using Vitalink.Domain.Enums;
using Vitalink.Infrastructure.Persistence;

namespace Vitalink.Infrastructure.Services;

public class DeviceService
{
    private readonly VitalinkDbContext _db;

    public DeviceService(VitalinkDbContext db) => _db = db;

    public async Task<Device> CreateAsync(CreateDeviceRequest req, CancellationToken ct)
    {
        if (await _db.Devices.AnyAsync(d => d.SerialNumber == req.SerialNumber.Trim(), ct))
            throw new ServiceException(409, "VALIDATION_FAILED", "Serial number already registered",
                new Dictionary<string, string[]> { ["serialNumber"] = new[] { "already registered" } });
        if (req.PatientId.HasValue && !await _db.PatientProfiles.AnyAsync(p => p.Id == req.PatientId.Value, ct))
            throw ServiceException.NotFound("Patient");
        var device = _db.Devices.Add(new Device
        {
            SerialNumber = req.SerialNumber.Trim(),
            DeviceType = Enum.Parse<DeviceType>(req.DeviceType),
            Model = req.Model, PatientId = req.PatientId,
            ConnectionStatus = ConnectionStatus.Unknown, CreatedAt = DateTime.UtcNow
        });
        await _db.SaveChangesAsync(ct);
        return device.Entity;
    }

    /// <summary>
    /// Assign/unassign. A device that already sent measurements cannot move to another patient:
    /// the composite FK would break (ERD v2 section 3 limitation) - the API rejects it honestly.
    /// </summary>
    public async Task AssignAsync(int deviceId, int? patientId, CancellationToken ct)
    {
        var device = await _db.Devices.FindAsync(new object?[] { deviceId }, ct)
            ?? throw ServiceException.NotFound("Device");
        if (patientId.HasValue && !await _db.PatientProfiles.AnyAsync(p => p.Id == patientId.Value, ct))
            throw ServiceException.NotFound("Patient");
        var moving = device.PatientId.HasValue && patientId != device.PatientId;
        if (moving && await _db.Measurements.AnyAsync(m => m.DeviceId == deviceId, ct))
            throw new ServiceException(409, "DEVICE_HAS_HISTORY",
                "This device already sent measurements and cannot move to another patient");
        device.PatientId = patientId;
        await _db.SaveChangesAsync(ct);
    }
}
