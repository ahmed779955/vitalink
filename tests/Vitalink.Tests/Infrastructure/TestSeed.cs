using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Vitalink.Domain.Entities;
using Vitalink.Domain.Enums;
using Vitalink.Infrastructure.Persistence;
using Vitalink.Infrastructure.Services;

namespace Vitalink.Tests.Infrastructure;

/// <summary>Builds the small world every integration test needs (2 doctors, 2 patients, 1 caregiver).</summary>
public static class TestSeed
{
    public const string Doctor1Email = "t-doctor1@vitalink.demo";
    public const string Doctor2Email = "t-doctor2@vitalink.demo";
    public const string Patient1Email = "t-patient1@vitalink.demo";
    public const string Patient2Email = "t-patient2@vitalink.demo";
    public const string Caregiver1Email = "t-caregiver1@vitalink.demo";

    public static async Task<(int doctor1, int doctor2, int patient1, int patient2, int caregiver1)> SeedAsync(
        IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<VitalinkDbContext>();
        var users = sp.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<ApplicationUser>>();
        var pw = VitalinkApiFactory.DemoPassword;

        var d1 = await SeedService.EnsureDoctor(users, db, Doctor1Email, "دكتور تجريبي ١", "Cardiology", pw);
        var d2 = await SeedService.EnsureDoctor(users, db, Doctor2Email, "دكتور تجريبي ٢", "Internal", pw);
        var p1 = await SeedService.EnsurePatient(users, db, Patient1Email, "مريض تجريبي ١", new DateOnly(1985, 1, 1), Gender.Male, pw);
        var p2 = await SeedService.EnsurePatient(users, db, Patient2Email, "مريض تجريبي ٢", new DateOnly(1990, 5, 5), Gender.Female, pw);
        var c1 = await SeedService.EnsureCaregiver(users, db, Caregiver1Email, "مرافق تجريبي ١", pw);

        db.DoctorPatientAssignments.Add(new DoctorPatientAssignment
        { DoctorId = d1.Id, PatientId = p1.Id, IsResponsible = true, AssignedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();
        return (d1.Id, d2.Id, p1.Id, p2.Id, c1.Id);
    }

    /// <summary>Registers a device; patientId null = registered but not linked (ingestion must answer 422).</summary>
    public static async Task<int> EnsureDeviceAsync(IServiceProvider services, string serialNumber, int? patientId)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VitalinkDbContext>();
        var device = new Device
        {
            SerialNumber = serialNumber,
            DeviceType = DeviceType.Simulator,
            Model = "SIM",
            PatientId = patientId,
            ConnectionStatus = ConnectionStatus.Unknown,
            CreatedAt = DateTime.UtcNow
        };
        db.Devices.Add(device);
        await db.SaveChangesAsync();
        return device.Id;
    }

    public static async Task<string> LoginAsync(HttpClient client, string email)
    {
        var res = await client.PostAsJsonAsync("/api/auth/login",
            new { email, password = VitalinkApiFactory.DemoPassword });
        res.EnsureSuccessStatusCode();
        var body = await res.Content.ReadFromJsonAsync<LoginResponseJson>();
        return body!.AccessToken;
    }

    public static HttpClient AsBearer(this HttpClient client, string token)
    {
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private record LoginResponseJson(string AccessToken, DateTime ExpiresAtUtc, object User);
}
