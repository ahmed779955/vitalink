using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Vitalink.Application.Common;
using Vitalink.Application.DTOs;
using Vitalink.Domain.Entities;
using Vitalink.Domain.Enums;
using Vitalink.Infrastructure.Persistence;

namespace Vitalink.Infrastructure.Services;

public class PatientService
{
    private readonly VitalinkDbContext _db;
    private readonly UserManager<ApplicationUser> _users;

    public PatientService(VitalinkDbContext db, UserManager<ApplicationUser> users)
    {
        _db = db;
        _users = users;
    }

    /// <summary>
    /// Creates User + PatientProfile + DoctorPatientAssignment in ONE transaction
    /// (the FK cannot force a profile to exist, so the backend guarantees it - ERD v2 s.1).
    /// The new doctor becomes responsible when the patient has no responsible doctor yet.
    /// </summary>
    public async Task<CreatePatientResponse> CreatePatientAsync(int doctorId, CreatePatientRequest req, CancellationToken ct)
    {
        var email = req.Email.Trim();
        if (await _users.FindByEmailAsync(email) != null)
            throw new ServiceException(409, "EMAIL_ALREADY_USED", "This email is already registered");

        var tempPassword = GenerateTemporaryPassword();
        await using var tx = await _db.Database.BeginTransactionAsync(ct);

        var user = new ApplicationUser
        {
            UserName = email, Email = email, FullName = req.FullName.Trim(),
            PhoneNumber = req.PhoneNumber, Role = Role.Patient, IsActive = true, CreatedAt = DateTime.UtcNow
        };
        var create = await _users.CreateAsync(user, tempPassword);
        if (!create.Succeeded)
            throw new ServiceException(400, "VALIDATION_FAILED", "Could not create the patient account",
                create.Errors.GroupBy(e => "account").ToDictionary(g => g.Key, g => g.Select(e => e.Description).ToArray()));

        _db.PatientProfiles.Add(new PatientProfile
        {
            Id = user.Id, Role = Role.Patient, DateOfBirth = req.DateOfBirth,
            Gender = Enum.Parse<Gender>(req.Gender),
            MedicalHistory = req.MedicalHistory, BaselineConditions = req.BaselineConditions, CreatedAt = DateTime.UtcNow
        });
        var hasResponsible = await _db.DoctorPatientAssignments
            .AnyAsync(a => a.PatientId == user.Id && a.EndedAt == null && a.IsResponsible, ct);
        _db.DoctorPatientAssignments.Add(new DoctorPatientAssignment
        {
            DoctorId = doctorId, PatientId = user.Id, IsResponsible = !hasResponsible, AssignedAt = DateTime.UtcNow
        });
        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new CreatePatientResponse(user.Id, user.FullName, email, tempPassword);
    }

    public async Task UpdatePatientAsync(int patientId, UpdatePatientRequest req, CancellationToken ct)
    {
        var profile = await _db.PatientProfiles.Include(p => p.User)
            .FirstOrDefaultAsync(p => p.Id == patientId, ct) ?? throw ServiceException.NotFound("Patient");
        profile.User.FullName = req.FullName.Trim();
        profile.User.PhoneNumber = req.PhoneNumber;
        profile.DateOfBirth = req.DateOfBirth;
        profile.Gender = Enum.Parse<Gender>(req.Gender);
        profile.MedicalHistory = req.MedicalHistory;
        profile.BaselineConditions = req.BaselineConditions;
        await _db.SaveChangesAsync(ct);
    }

    public async Task SetStatusAsync(int patientId, bool isActive, CancellationToken ct)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == patientId && u.Role == Role.Patient, ct)
            ?? throw ServiceException.NotFound("Patient");
        user.IsActive = isActive; // deactivate, never hard-delete (ERD v2 section 6)
        await _db.SaveChangesAsync(ct);
    }

    // Meets the configured password policy while staying readable for a demo handover.
    private static string GenerateTemporaryPassword()
    {
        const string letters = "abcdefghjkmnpqrstuvwxyz";
        var suffix = string.Create(6, letters, (span, src) =>
        {
            for (var i = 0; i < span.Length; i++) span[i] = src[RandomNumberGenerator.GetInt32(src.Length)];
        });
        return $"Vl{RandomNumberGenerator.GetInt32(100, 999)}{suffix}X";
    }
}
