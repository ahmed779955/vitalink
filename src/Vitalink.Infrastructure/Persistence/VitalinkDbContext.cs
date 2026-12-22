using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Vitalink.Domain.Entities;

namespace Vitalink.Infrastructure.Persistence;

/// <summary>
/// IdentityUserContext (not IdentityDbContext) on purpose: owner decision = no Identity role
/// tables, the role lives in Users.Role and travels in the JWT as a claim.
/// </summary>
public class VitalinkDbContext : IdentityUserContext<ApplicationUser, int>
{
    public VitalinkDbContext(DbContextOptions<VitalinkDbContext> options) : base(options) { }

    public DbSet<DoctorProfile> DoctorProfiles => Set<DoctorProfile>();
    public DbSet<PatientProfile> PatientProfiles => Set<PatientProfile>();
    public DbSet<CaregiverProfile> CaregiverProfiles => Set<CaregiverProfile>();
    public DbSet<EmergencyContact> EmergencyContacts => Set<EmergencyContact>();
    public DbSet<DoctorPatientAssignment> DoctorPatientAssignments => Set<DoctorPatientAssignment>();
    public DbSet<CaregiverPatientAssignment> CaregiverPatientAssignments => Set<CaregiverPatientAssignment>();
    public DbSet<Device> Devices => Set<Device>();
    public DbSet<MeasurementType> MeasurementTypes => Set<MeasurementType>();
    public DbSet<Measurement> Measurements => Set<Measurement>();
    public DbSet<MeasurementValue> MeasurementValues => Set<MeasurementValue>();
    public DbSet<RiskAssessment> RiskAssessments => Set<RiskAssessment>();
    public DbSet<Alert> Alerts => Set<Alert>();
    public DbSet<AlertRecipient> AlertRecipients => Set<AlertRecipient>();
    public DbSet<HardwareCommand> HardwareCommands => Set<HardwareCommand>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);
        b.ApplyConfigurationsFromAssembly(typeof(VitalinkDbContext).Assembly);
    }
}
