using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Vitalink.Domain.Entities;
using Vitalink.Domain.Enums;

namespace Vitalink.Infrastructure.Persistence.Configurations;

public class ApplicationUserConfiguration : IEntityTypeConfiguration<ApplicationUser>
{
    public void Configure(EntityTypeBuilder<ApplicationUser> b)
    {
        b.ToTable("Users");
        b.Property(u => u.FullName).HasMaxLength(200).IsRequired();
        b.Property(u => u.Role).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(u => u.CreatedAt).HasColumnType("datetime2");
        b.ToTable(t => t.HasCheckConstraint("CK_Users_Role", "[Role] IN ('Doctor','Patient','Caregiver')"));
        // Composite unique (Id, Role): the target of the profile tables' composite FKs (ERD v2 section 1).
        b.HasAlternateKey(u => new { u.Id, u.Role });
        // One account per email (normalized, like Identity's NormalizedUserName index).
        b.HasIndex(u => u.NormalizedEmail).IsUnique();
        b.Property(u => u.Email).HasMaxLength(256).IsRequired();
        b.Property(u => u.PhoneNumber).HasMaxLength(50);
    }
}

public class DoctorProfileConfiguration : IEntityTypeConfiguration<DoctorProfile>
{
    public void Configure(EntityTypeBuilder<DoctorProfile> b)
    {
        b.ToTable("DoctorProfiles", t =>
        {
            t.HasCheckConstraint("CK_DoctorProfiles_Role", "[Role] = 'Doctor'");
        });
        b.HasKey(p => p.Id);
        b.Property(p => p.Id).ValueGeneratedNever();
        b.Property(p => p.Role).HasConversion<string>().HasMaxLength(20).HasDefaultValue(Role.Doctor);
        b.Property(p => p.Specialty).HasMaxLength(120);
        // Composite FK (Id, Role) -> Users(Id, Role): a profile can only exist for a user of its role.
        b.HasOne(p => p.User).WithOne(u => u.DoctorProfile)
            .HasForeignKey<DoctorProfile>(p => new { p.Id, p.Role })
            .HasPrincipalKey<ApplicationUser>(u => new { u.Id, u.Role })
            .OnDelete(DeleteBehavior.NoAction);
    }
}

public class PatientProfileConfiguration : IEntityTypeConfiguration<PatientProfile>
{
    public void Configure(EntityTypeBuilder<PatientProfile> b)
    {
        b.ToTable("PatientProfiles", t => t.HasCheckConstraint("CK_PatientProfiles_Role", "[Role] = 'Patient'"));
        b.HasKey(p => p.Id);
        b.Property(p => p.Id).ValueGeneratedNever();
        b.Property(p => p.Role).HasConversion<string>().HasMaxLength(20).HasDefaultValue(Role.Patient);
        b.Property(p => p.Gender).HasConversion<string>().HasMaxLength(10);
        b.Property(p => p.MedicalHistory).HasColumnType("nvarchar(max)");
        b.Property(p => p.BaselineConditions).HasColumnType("nvarchar(max)");
        b.HasOne(p => p.User).WithOne(u => u.PatientProfile)
            .HasForeignKey<PatientProfile>(p => new { p.Id, p.Role })
            .HasPrincipalKey<ApplicationUser>(u => new { u.Id, u.Role })
            .OnDelete(DeleteBehavior.NoAction);
    }
}

public class CaregiverProfileConfiguration : IEntityTypeConfiguration<CaregiverProfile>
{
    public void Configure(EntityTypeBuilder<CaregiverProfile> b)
    {
        b.ToTable("CaregiverProfiles", t => t.HasCheckConstraint("CK_CaregiverProfiles_Role", "[Role] = 'Caregiver'"));
        b.HasKey(p => p.Id);
        b.Property(p => p.Id).ValueGeneratedNever();
        b.Property(p => p.Role).HasConversion<string>().HasMaxLength(20).HasDefaultValue(Role.Caregiver);
        b.HasOne(p => p.User).WithOne(u => u.CaregiverProfile)
            .HasForeignKey<CaregiverProfile>(p => new { p.Id, p.Role })
            .HasPrincipalKey<ApplicationUser>(u => new { u.Id, u.Role })
            .OnDelete(DeleteBehavior.NoAction);
    }
}

public class EmergencyContactConfiguration : IEntityTypeConfiguration<EmergencyContact>
{
    public void Configure(EntityTypeBuilder<EmergencyContact> b)
    {
        b.ToTable("EmergencyContacts");
        b.Property(e => e.FullName).HasMaxLength(200).IsRequired();
        b.Property(e => e.Relationship).HasMaxLength(80).IsRequired();
        b.Property(e => e.PhoneNumber).HasMaxLength(50).IsRequired();
        b.HasOne(e => e.Patient).WithMany(p => p.EmergencyContacts)
            .HasForeignKey(e => e.PatientId).OnDelete(DeleteBehavior.NoAction);
    }
}
