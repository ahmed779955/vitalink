using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Vitalink.Domain.Entities;
using Vitalink.Domain.Enums;
using Vitalink.Infrastructure.Persistence;

namespace Vitalink.Infrastructure.Services;

/// <summary>
/// Development seeding. Phase 2: the three base accounts so each role can log in.
/// Phase 6 extends this with the full synthetic dataset (patients, devices, history)
/// through the real ingestion pipeline. Idempotent: existing emails are skipped.
/// All people and emails are synthetic (vitalink.demo domain); the demo password comes
/// from user-secrets (Seed:DemoPassword) and is never committed.
/// </summary>
public static class SeedService
{
    public static async Task SeedBaseAccountsAsync(IServiceProvider services, CancellationToken ct = default)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<VitalinkDbContext>();
        var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
        var config = sp.GetRequiredService<IConfiguration>();
        var logger = sp.GetRequiredService<ILoggerFactory>().CreateLogger("Vitalink.Seed");

        var password = config["Seed:DemoPassword"];
        if (string.IsNullOrWhiteSpace(password))
        {
            logger.LogWarning("Seed:DemoPassword is not set (dotnet user-secrets). Skipping account seeding.");
            return;
        }

        await EnsureDoctor(users, db, "doctor1@vitalink.demo", "د. هبة الشريف", "Cardiology", password);
        await EnsureDoctor(users, db, "doctor2@vitalink.demo", "د. كريم منصور", "Internal medicine", password);
        await EnsurePatient(users, db, "patient1@vitalink.demo", "محمد عبد الرحمن", new DateOnly(1980, 3, 14), Gender.Male, password);
        await EnsureCaregiver(users, db, "caregiver1@vitalink.demo", "سارة محمود", password);
    }

    public static async Task<ApplicationUser> EnsureUser(UserManager<ApplicationUser> users, string email, string fullName, Role role, string password)
    {
        var existing = await users.FindByEmailAsync(email);
        if (existing != null) return existing;
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = fullName,
            Role = role,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
        var result = await users.CreateAsync(user, password);
        if (!result.Succeeded)
            throw new InvalidOperationException("Seed user creation failed: " + string.Join(";", result.Errors.Select(e => e.Code)));
        return user;
    }

    public static async Task<ApplicationUser> EnsureDoctor(UserManager<ApplicationUser> users, VitalinkDbContext db, string email, string name, string specialty, string password)
    {
        var user = await EnsureUser(users, email, name, Role.Doctor, password);
        if (!await db.DoctorProfiles.AnyAsync(p => p.Id == user.Id))
        {
            db.DoctorProfiles.Add(new DoctorProfile { Id = user.Id, Role = Role.Doctor, Specialty = specialty, CreatedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
        }
        return user;
    }

    public static async Task<ApplicationUser> EnsurePatient(UserManager<ApplicationUser> users, VitalinkDbContext db, string email, string name, DateOnly dob, Gender gender, string password, string? medicalHistory = null, string? baseline = null)
    {
        var user = await EnsureUser(users, email, name, Role.Patient, password);
        if (!await db.PatientProfiles.AnyAsync(p => p.Id == user.Id))
        {
            db.PatientProfiles.Add(new PatientProfile
            {
                Id = user.Id, Role = Role.Patient, DateOfBirth = dob, Gender = gender,
                MedicalHistory = medicalHistory, BaselineConditions = baseline, CreatedAt = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }
        return user;
    }

    public static async Task<ApplicationUser> EnsureCaregiver(UserManager<ApplicationUser> users, VitalinkDbContext db, string email, string name, string password)
    {
        var user = await EnsureUser(users, email, name, Role.Caregiver, password);
        if (!await db.CaregiverProfiles.AnyAsync(p => p.Id == user.Id))
        {
            db.CaregiverProfiles.Add(new CaregiverProfile { Id = user.Id, Role = Role.Caregiver, CreatedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
        }
        return user;
    }
}
