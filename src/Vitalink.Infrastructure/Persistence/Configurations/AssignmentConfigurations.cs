using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Vitalink.Domain.Entities;

namespace Vitalink.Infrastructure.Persistence.Configurations;

public class DoctorPatientAssignmentConfiguration : IEntityTypeConfiguration<DoctorPatientAssignment>
{
    public void Configure(EntityTypeBuilder<DoctorPatientAssignment> b)
    {
        b.ToTable("DoctorPatientAssignments", t =>
            t.HasCheckConstraint("CK_DPA_EndedAfterAssigned", "[EndedAt] IS NULL OR [EndedAt] >= [AssignedAt]"));
        b.HasOne(a => a.Doctor).WithMany(d => d.Assignments)
            .HasForeignKey(a => a.DoctorId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne(a => a.Patient).WithMany(p => p.DoctorAssignments)
            .HasForeignKey(a => a.PatientId).OnDelete(DeleteBehavior.NoAction);
        // One ACTIVE assignment per doctor+patient; history rows (EndedAt set) are exempt.
        b.HasIndex(a => new { a.DoctorId, a.PatientId }).IsUnique().HasFilter("[EndedAt] IS NULL");
    }
}

public class CaregiverPatientAssignmentConfiguration : IEntityTypeConfiguration<CaregiverPatientAssignment>
{
    public void Configure(EntityTypeBuilder<CaregiverPatientAssignment> b)
    {
        b.ToTable("CaregiverPatientAssignments", t =>
            t.HasCheckConstraint("CK_CPA_EndedAfterConsent", "[EndedAt] IS NULL OR [EndedAt] >= [ConsentAt]"));
        b.Property(a => a.Relationship).HasMaxLength(80).IsRequired();
        b.HasOne(a => a.Caregiver).WithMany(c => c.Assignments)
            .HasForeignKey(a => a.CaregiverId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne(a => a.Patient).WithMany(p => p.CaregiverAssignments)
            .HasForeignKey(a => a.PatientId).OnDelete(DeleteBehavior.NoAction);
        b.HasIndex(a => new { a.CaregiverId, a.PatientId }).IsUnique().HasFilter("[EndedAt] IS NULL");
    }
}

public class DeviceConfiguration : IEntityTypeConfiguration<Device>
{
    public void Configure(EntityTypeBuilder<Device> b)
    {
        b.ToTable("Devices", t =>
        {
            t.HasCheckConstraint("CK_Devices_DeviceType", "[DeviceType] IN ('Wearable','BloodPressureMonitor','GlucoseMeter','Simulator')");
            t.HasCheckConstraint("CK_Devices_ConnectionStatus", "[ConnectionStatus] IN ('Unknown','Online','Offline')");
        });
        b.Property(d => d.SerialNumber).HasMaxLength(64).IsRequired();
        b.HasIndex(d => d.SerialNumber).IsUnique();
        b.Property(d => d.DeviceType).HasConversion<string>().HasMaxLength(30);
        b.Property(d => d.ConnectionStatus).HasConversion<string>().HasMaxLength(20);
        b.Property(d => d.Model).HasMaxLength(120);
        b.HasOne(d => d.Patient).WithMany(p => p.Devices)
            .HasForeignKey(d => d.PatientId).OnDelete(DeleteBehavior.NoAction);
        // UNIQUE (Id, PatientId): target of the composite FKs from Measurements and HardwareCommands.
        // (Id alone is already unique, so NULL PatientId rows coexist fine.)
        b.HasIndex(d => new { d.Id, d.PatientId }).IsUnique();
    }
}
