using System.Diagnostics;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Vitalink.Application.Alerts;
using Vitalink.Application.Measurements;
using Vitalink.Domain.Entities;
using Vitalink.Domain.Enums;
using Vitalink.Infrastructure.Persistence;

namespace Vitalink.Infrastructure.Services;

/// <summary>
/// The full synthetic demo dataset (docs/07): 2 doctors, 8 patients, 3 caregivers, devices,
/// emergency contacts and ~24h of history per patient. History goes through the REAL ingestion
/// pipeline (validation, unit conversion, rule assessment, alert engine) - nothing is inserted
/// straight into Measurements/Alerts. The few demo alerts are opened by the alert engine through
/// the AI-silence fallback path; only their later lifecycle state (acknowledged / resolved /
/// auto-closed) is set directly so every UI screen has data on first launch.
/// Run with: dotnet run --project src/Vitalink.Api -- seed
/// </summary>
public static class SeedDemoData
{
    public record SeedSummary(int Patients, int Devices, int Measurements, int Values, int Alerts, TimeSpan Elapsed);

    private const int HistoryHours = 24;
    private const int IntervalMinutes = 2;

    private sealed record PatientSpec(
        string Email, string Name, DateOnly Dob, Gender Gender, string? History, string? Baseline,
        string DeviceSerial, DeviceType DeviceType, double Hr, double Spo2, double Temp, double Sys, double Dia);

    private static readonly PatientSpec[] Patients =
    {
        new("patient1@vitalink.demo", "محمد عبد الرحمن", new DateOnly(1980, 3, 14), Gender.Male,
            "ارتفاع ضغط الدم - تحت المتابعة", "ضغط مرتفع", "SIM-001", DeviceType.Simulator, 74, 97, 36.7, 128, 82),
        new("patient2@vitalink.demo", "فاطمة السيد", new DateOnly(1955, 7, 2), Gender.Female,
            "انسداد رئوي مزمن (COPD)", "نقص أكسجين مزمن", "SIM-002", DeviceType.Wearable, 82, 93, 36.8, 132, 84),
        new("patient3@vitalink.demo", "أحمد كمال", new DateOnly(1968, 11, 20), Gender.Male,
            "ارتفاع ضغط الدم من الدرجة الثانية", "ضغط مرتفع", "SIM-003", DeviceType.Wearable, 78, 96, 36.6, 152, 96),
        new("patient4@vitalink.demo", "منى حسن", new DateOnly(1990, 1, 30), Gender.Female,
            "لا يوجد تاريخ مرضي مؤثر", "طبيعي", "SIM-004", DeviceType.Wearable, 71, 98, 36.5, 118, 76),
        new("patient5@vitalink.demo", "خالد إبراهيم", new DateOnly(1975, 9, 9), Gender.Male,
            "سكري من النوع الثاني", "سكر مرتفع", "SIM-005", DeviceType.Wearable, 80, 97, 36.7, 134, 86),
        new("patient6@vitalink.demo", "سلمى فتحي", new DateOnly(1996, 4, 17), Gender.Female,
            "لا يوجد تاريخ مرضي مؤثر", "طبيعي", "SIM-006", DeviceType.Wearable, 76, 98, 36.6, 116, 74),
        new("patient7@vitalink.demo", "عمر شريف", new DateOnly(1948, 6, 25), Gender.Male,
            "بطء ضربات القلب - منظم ضربات مزروع", "بطء نبض", "SIM-007", DeviceType.Wearable, 55, 96, 36.4, 124, 78),
        new("patient8@vitalink.demo", "هدى مصطفى", new DateOnly(1985, 12, 5), Gender.Female,
            "لا يوجد تاريخ مرضي مؤثر", "طبيعي", "SIM-008", DeviceType.Wearable, 73, 97, 36.6, 122, 80)
    };

    public static async Task<SeedSummary> SeedAsync(IServiceProvider services, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<VitalinkDbContext>();
        var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
        var config = sp.GetRequiredService<IConfiguration>();
        var logger = sp.GetRequiredService<ILoggerFactory>().CreateLogger("Seed");

        var password = config["Seed:DemoPassword"];
        if (string.IsNullOrWhiteSpace(password))
            throw new InvalidOperationException(
                "Seed:DemoPassword is not set. Run: dotnet user-secrets set \"Seed:DemoPassword\" \"Demo1234\" --project src/Vitalink.Api");

        // ---- accounts
        var doctor1 = await SeedService.EnsureDoctor(users, db, "doctor1@vitalink.demo", "د. هبة الشريف", "أمراض القلب", password);
        var doctor2 = await SeedService.EnsureDoctor(users, db, "doctor2@vitalink.demo", "د. كريم منصور", "الباطنة العامة", password);
        var caregiver1 = await SeedService.EnsureCaregiver(users, db, "caregiver1@vitalink.demo", "سارة محمود", password);
        var caregiver2 = await SeedService.EnsureCaregiver(users, db, "caregiver2@vitalink.demo", "ياسمين عبد الله", password);
        var caregiver3 = await SeedService.EnsureCaregiver(users, db, "caregiver3@vitalink.demo", "طارق سعيد", password);

        var patientUsers = new List<ApplicationUser>();
        foreach (var spec in Patients)
            patientUsers.Add(await SeedService.EnsurePatient(users, db, spec.Email, spec.Name, spec.Dob, spec.Gender, password, spec.History, spec.Baseline));

        // ---- care team: doctor1 has patients 1-4, doctor2 has 5-8; patient1 also has doctor2;
        // patient8 deliberately has NO responsible doctor (docs/07) so the fallback path is visible.
        await EnsureAssignment(db, doctor1.Id, patientUsers[0].Id, responsible: true);
        await EnsureAssignment(db, doctor2.Id, patientUsers[0].Id, responsible: false);
        for (var i = 1; i <= 3; i++) await EnsureAssignment(db, doctor1.Id, patientUsers[i].Id, responsible: true);
        for (var i = 4; i <= 7; i++) await EnsureAssignment(db, doctor2.Id, patientUsers[i].Id, responsible: i != 7);

        await EnsureCaregiverLink(db, caregiver1.Id, patientUsers[0].Id, consented: true, criticalAlerts: true);
        await EnsureCaregiverLink(db, caregiver2.Id, patientUsers[1].Id, consented: false, criticalAlerts: true); // pending consent demo
        await EnsureCaregiverLink(db, caregiver3.Id, patientUsers[2].Id, consented: true, criticalAlerts: false);

        // ---- devices + emergency contacts
        var devices = new List<Device>();
        for (var i = 0; i < Patients.Length; i++)
            devices.Add(await EnsureDevice(db, Patients[i].DeviceSerial, Patients[i].DeviceType, patientUsers[i].Id));
        await EnsureDevice(db, "SIM-BP-001", DeviceType.BloodPressureMonitor, patientUsers[0].Id);

        for (var i = 0; i < patientUsers.Count; i++)
        {
            await EnsureEmergencyContact(db, patientUsers[i].Id, $"قريب {i + 1}", "ابن", $"+20100000{i + 100:0000}");
            if (i % 2 == 0)
                await EnsureEmergencyContact(db, patientUsers[i].Id, $"قريب {i + 1} ب", "زوج/زوجة", $"+20100000{i + 500:0000}");
        }
        await db.SaveChangesAsync(ct);

        // ---- history through the real ingestion pipeline
        var alreadySeeded = await db.Measurements.AnyAsync(ct);
        var measurements = 0;
        var values = 0;
        if (!alreadySeeded)
        {
            var random = new Random(20261205); // deterministic demo data
            var end = DateTime.UtcNow.AddMinutes(-1);
            var start = end.AddHours(-HistoryHours);
            var steps = (int)((end - start).TotalMinutes / IntervalMinutes);

            for (var p = 0; p < Patients.Length; p++)
            {
                var spec = Patients[p];
                var device = devices[p];
                // smooth random walk around the patient's baseline
                var hr = spec.Hr;
                var spo2 = spec.Spo2;
                var temp = spec.Temp;
                var sys = spec.Sys;
                var dia = spec.Dia;

                for (var step = 0; step < steps; step++)
                {
                    var at = start.AddMinutes(step * IntervalMinutes);

                    // a deliberate connectivity gap for two patients (docs/07: gaps in the history)
                    if ((p == 2 || p == 5) && step > steps * 0.45 && step < steps * 0.45 + 25) continue;

                    hr = Walk(random, hr, spec.Hr, 2.0, 35, 185);
                    spo2 = Walk(random, spo2, spec.Spo2, 0.6, 82, 100);
                    temp = Walk(random, temp, spec.Temp, 0.05, 35.0, 40.5);
                    sys = Walk(random, sys, spec.Sys, 1.5, 85, 200);
                    dia = Walk(random, dia, spec.Dia, 1.0, 50, 125);

                    var request = new IngestMeasurementRequest(
                        Guid.NewGuid(), device.SerialNumber, nameof(MeasurementSource.Simulator),
                        step, at,
                        new List<MeasurementValueInput>
                        {
                            new("HeartRate", Math.Round(hr, 0), "bpm"),
                            new("SpO2", Math.Round(spo2, 0), "%"),
                            new("Temperature", Math.Round(temp, 1), "C"),
                            new("SystolicBloodPressure", Math.Round(sys, 0), "mmHg"),
                            new("DiastolicBloodPressure", Math.Round(dia, 0), "mmHg")
                        });

                    await IngestInFreshScopeAsync(services, request, ct);
                    measurements++;
                    values += 5;
                }
            }
            logger.LogInformation("Seeded {Measurements} measurements ({Values} values)", measurements, values);
        }
        else
        {
            logger.LogInformation("History already present - skipping generation");
        }

        // ---- demo alerts through the alert engine (AI-silence fallback path)
        var alerts = await CreateDemoAlertsAsync(services, patientUsers, devices, doctor1.Id, ct);

        sw.Stop();
        return new SeedSummary(Patients.Length, devices.Count + 1, measurements, values, alerts, sw.Elapsed);
    }

    private static double Walk(Random random, double current, double baseline, double sigma, double min, double max)
    {
        // mean-reverting random walk: stays plausible, drifts slowly around the baseline
        var pull = (baseline - current) * 0.15;
        var next = current + pull + (random.NextDouble() - 0.5) * 2 * sigma;
        return Math.Clamp(next, min, max);
    }

    private static async Task IngestInFreshScopeAsync(IServiceProvider services, IngestMeasurementRequest request, CancellationToken ct)
    {
        using var scope = services.CreateScope();
        var ingestion = scope.ServiceProvider.GetRequiredService<IngestionService>();
        await ingestion.IngestAsync(request, ct);
    }

    private static async Task<int> CreateDemoAlertsAsync(IServiceProvider services, List<ApplicationUser> patients,
        List<Device> devices, int doctor1Id, CancellationToken ct)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<VitalinkDbContext>();
        var ingestion = sp.GetRequiredService<IngestionService>();
        var alertService = sp.GetRequiredService<AlertService>();

        var created = 0;

        // A Warning needs ConsecutiveWarningToOpen (2) readings, so warning demos post two spikes.
        async Task<Guid?> SpikeAsync(int patientIndex, string type, double value, string unit, string code, int repeat = 1)
        {
            RiskAssessment? assessment = null;
            for (var i = 0; i < repeat; i++)
            {
                var request = new IngestMeasurementRequest(Guid.NewGuid(), devices[patientIndex].SerialNumber,
                    nameof(MeasurementSource.Simulator), 9000 + patientIndex * 10 + i, DateTime.UtcNow.AddMinutes(-2 + i),
                    new List<MeasurementValueInput> { new(type, value, unit) });
                var (_, measurement) = await ingestion.IngestAsync(request, ct);
                assessment = await db.RiskAssessments
                    .Where(r => r.MeasurementId == measurement.Id && r.Source == AssessmentSource.RuleBased)
                    .OrderByDescending(r => r.Id).FirstAsync(ct);
            }

            // The AI service is not running during seeding, so the honest path is the fallback.
            await alertService.ProcessAssessmentAsync(assessment!, ct, AlertTriggerKind.RuleFallback);
            await db.SaveChangesAsync(ct);

            var alert = await db.Alerts.Where(a => a.PatientId == patients[patientIndex].Id && a.AlertType == code)
                .OrderByDescending(a => a.OpenedAt).FirstOrDefaultAsync(ct);
            if (alert != null) created++;
            return alert?.AlertId;
        }

        // patient2: open Critical alert (stays Active)
        await SpikeAsync(1, "SpO2", 85, "%", "SPO2_LOW");

        // patient3: Warning alert, acknowledged by the responsible doctor
        var warningId = await SpikeAsync(2, "SystolicBloodPressure", 160, "mmHg", "BP_SYSTOLIC_HIGH", repeat: 2);
        if (warningId.HasValue) await MarkAsync(db, warningId.Value, AlertStatus.Acknowledged, doctor1Id, ct);

        // patient4: Critical alert already resolved by the doctor
        var resolvedId = await SpikeAsync(3, "HeartRate", 148, "bpm", "HEART_RATE_HIGH");
        if (resolvedId.HasValue) await MarkAsync(db, resolvedId.Value, AlertStatus.Resolved, doctor1Id, ct);

        // patient7: Warning alert auto-closed after the readings went back to normal
        var closedId = await SpikeAsync(6, "HeartRate", 45, "bpm", "HEART_RATE_LOW", repeat: 2);
        if (closedId.HasValue) await MarkAsync(db, closedId.Value, AlertStatus.AutoClosed, null, ct);

        return created;
    }

    /// <summary>
    /// Sets the demo lifecycle state of an alert that the engine already opened. Acknowledge and
    /// resolve are normal user actions; doing them here just means the demo starts with history.
    /// </summary>
    private static async Task MarkAsync(VitalinkDbContext db, Guid alertId, AlertStatus status, int? resolvedBy, CancellationToken ct)
    {
        var alert = await db.Alerts.Include(a => a.Recipients).FirstAsync(a => a.AlertId == alertId, ct);
        var now = DateTime.UtcNow;
        alert.Status = status;
        if (status == AlertStatus.Acknowledged)
        {
            foreach (var recipient in alert.Recipients)
            {
                recipient.ReadAt ??= now;
                recipient.AcknowledgedAt ??= now;
            }
        }
        else
        {
            alert.ResolvedAt = now;
            alert.ResolvedByUserId = resolvedBy;
        }
        await db.SaveChangesAsync(ct);
    }

    private static async Task EnsureAssignment(VitalinkDbContext db, int doctorId, int patientId, bool responsible)
    {
        if (await db.DoctorPatientAssignments.AnyAsync(a => a.DoctorId == doctorId && a.PatientId == patientId && a.EndedAt == null))
            return;
        db.DoctorPatientAssignments.Add(new DoctorPatientAssignment
        {
            DoctorId = doctorId, PatientId = patientId, IsResponsible = responsible, AssignedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
    }

    private static async Task EnsureCaregiverLink(VitalinkDbContext db, int caregiverId, int patientId,
        bool consented, bool criticalAlerts)
    {
        if (await db.CaregiverPatientAssignments.AnyAsync(a => a.CaregiverId == caregiverId && a.PatientId == patientId && a.EndedAt == null))
            return;
        db.CaregiverPatientAssignments.Add(new CaregiverPatientAssignment
        {
            CaregiverId = caregiverId,
            PatientId = patientId,
            Relationship = "ابن",
            CanReceiveCriticalAlerts = criticalAlerts,
            AssignedAt = DateTime.UtcNow,
            ConsentAt = consented ? DateTime.UtcNow : null
        });
        await db.SaveChangesAsync();
    }

    private static async Task<Device> EnsureDevice(VitalinkDbContext db, string serial, DeviceType type, int patientId)
    {
        var device = await db.Devices.FirstOrDefaultAsync(d => d.SerialNumber == serial);
        if (device != null) return device;
        device = new Device
        {
            SerialNumber = serial, DeviceType = type, Model = "VITALINK-SIM",
            PatientId = patientId, ConnectionStatus = ConnectionStatus.Unknown, CreatedAt = DateTime.UtcNow
        };
        db.Devices.Add(device);
        await db.SaveChangesAsync();
        return device;
    }

    private static async Task EnsureEmergencyContact(VitalinkDbContext db, int patientId, string name, string relation, string phone)
    {
        if (await db.EmergencyContacts.AnyAsync(c => c.PatientId == patientId && c.FullName == name)) return;
        db.EmergencyContacts.Add(new EmergencyContact
        {
            PatientId = patientId, FullName = name, Relationship = relation, PhoneNumber = phone, CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
    }
}
