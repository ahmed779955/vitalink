using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Vitalink.Domain.Entities;

namespace Vitalink.Infrastructure.Persistence.Configurations;

public class MeasurementTypeConfiguration : IEntityTypeConfiguration<MeasurementType>
{
    public void Configure(EntityTypeBuilder<MeasurementType> b)
    {
        b.ToTable("MeasurementTypes", t =>
            t.HasCheckConstraint("CK_MeasurementTypes_Range", "[MinPlausibleValue] IS NULL OR [MaxPlausibleValue] IS NULL OR [MinPlausibleValue] <= [MaxPlausibleValue]"));
        b.Property(t => t.Code).HasMaxLength(40).IsRequired();
        b.HasIndex(t => t.Code).IsUnique();
        b.Property(t => t.DisplayName).HasMaxLength(120).IsRequired();
        b.Property(t => t.Unit).HasMaxLength(20).IsRequired();
        b.Property(t => t.MinPlausibleValue).HasColumnType("decimal(10,3)");
        b.Property(t => t.MaxPlausibleValue).HasColumnType("decimal(10,3)");

        // Reference data seeded by migration (docs/03). Min/Max are SENSOR-SANITY limits
        // (reject impossible readings), NOT medical thresholds.
        b.HasData(
            new MeasurementType { Id = 1, Code = "HeartRate", DisplayName = "Heart rate", Unit = "bpm", MinPlausibleValue = 0, MaxPlausibleValue = 300 },
            new MeasurementType { Id = 2, Code = "SpO2", DisplayName = "Blood oxygen saturation", Unit = "%", MinPlausibleValue = 0, MaxPlausibleValue = 100 },
            new MeasurementType { Id = 3, Code = "Temperature", DisplayName = "Body temperature", Unit = "C", MinPlausibleValue = 20, MaxPlausibleValue = 45 },
            new MeasurementType { Id = 4, Code = "SystolicBloodPressure", DisplayName = "Systolic blood pressure", Unit = "mmHg", MinPlausibleValue = 0, MaxPlausibleValue = 350 },
            new MeasurementType { Id = 5, Code = "DiastolicBloodPressure", DisplayName = "Diastolic blood pressure", Unit = "mmHg", MinPlausibleValue = 0, MaxPlausibleValue = 250 },
            new MeasurementType { Id = 6, Code = "PulseRate", DisplayName = "Pulse rate (from BP device)", Unit = "bpm", MinPlausibleValue = 0, MaxPlausibleValue = 300 },
            new MeasurementType { Id = 7, Code = "BloodGlucose", DisplayName = "Blood glucose", Unit = "mg/dL", MinPlausibleValue = 0, MaxPlausibleValue = 1000 },
            new MeasurementType { Id = 8, Code = "RespiratoryRate", DisplayName = "Respiratory rate", Unit = "breaths/min", MinPlausibleValue = 0, MaxPlausibleValue = 100 },
            new MeasurementType { Id = 9, Code = "MeanArterialPressure", DisplayName = "Mean arterial pressure", Unit = "mmHg", MinPlausibleValue = 0, MaxPlausibleValue = 300 });
    }
}

public class MeasurementConfiguration : IEntityTypeConfiguration<Measurement>
{
    public void Configure(EntityTypeBuilder<Measurement> b)
    {
        b.ToTable("Measurements", t =>
            t.HasCheckConstraint("CK_Measurements_Source", "[Source] IN ('Device','Simulator','Manual')"));
        b.Property(m => m.Source).HasConversion<string>().HasMaxLength(20);
        b.Property(m => m.PayloadHash).HasMaxLength(64).IsRequired();
        b.HasIndex(m => m.EventId).IsUnique(); // idempotent ingestion
        b.HasIndex(m => new { m.PatientId, m.MeasuredAt }).IsDescending(false, true);
        b.HasIndex(m => new { m.DeviceId, m.MeasuredAt });
        // UNIQUE (Id, PatientId): target of the composite FK from RiskAssessments.
        b.HasIndex(m => new { m.Id, m.PatientId }).IsUnique();
        b.HasOne(m => m.Device).WithMany(d => d.Measurements)
            .HasForeignKey(m => m.DeviceId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne(m => m.Patient).WithMany(p => p.Measurements)
            .HasForeignKey(m => m.PatientId).OnDelete(DeleteBehavior.NoAction);
    }
}

public class MeasurementValueConfiguration : IEntityTypeConfiguration<MeasurementValue>
{
    public void Configure(EntityTypeBuilder<MeasurementValue> b)
    {
        b.ToTable("MeasurementValues");
        b.Property(v => v.Value).HasColumnType("decimal(10,3)");
        b.HasIndex(v => new { v.MeasurementId, v.MeasurementTypeId }).IsUnique();
        // The ONE cascade in the schema: values belong to their batch (ERD v2 section 6).
        b.HasOne(v => v.Measurement).WithMany(m => m.Values)
            .HasForeignKey(v => v.MeasurementId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(v => v.MeasurementType).WithMany()
            .HasForeignKey(v => v.MeasurementTypeId).OnDelete(DeleteBehavior.NoAction);
    }
}

public class RiskAssessmentConfiguration : IEntityTypeConfiguration<RiskAssessment>
{
    public void Configure(EntityTypeBuilder<RiskAssessment> b)
    {
        b.ToTable("RiskAssessments", t =>
        {
            t.HasCheckConstraint("CK_RiskAssessments_Source", "[Source] IN ('RuleBased','AiModel')");
            t.HasCheckConstraint("CK_RiskAssessments_RiskLevel", "[RiskLevel] IN ('Normal','Warning','Critical')");
        });
        b.Property(r => r.Source).HasConversion<string>().HasMaxLength(20);
        b.Property(r => r.RiskLevel).HasConversion<string>().HasMaxLength(20);
        b.Property(r => r.ModelVersion).HasMaxLength(120).IsRequired();
        b.Property(r => r.FindingsJson).HasColumnType("nvarchar(max)").HasDefaultValue("[]");
        b.Property(r => r.RiskScore).HasColumnType("decimal(6,4)");
        b.Property(r => r.ConfidenceScore).HasColumnType("decimal(6,4)");
        b.Property(r => r.Explanation).HasColumnType("nvarchar(max)");
        // Retried POST of the same version -> one row (idempotency, docs/04).
        b.HasIndex(r => new { r.MeasurementId, r.Source, r.ModelVersion }).IsUnique();
        // UNIQUE (Id, PatientId): target of the Alerts composite FKs.
        b.HasIndex(r => new { r.Id, r.PatientId }).IsUnique();
        b.HasOne(r => r.Measurement).WithMany(m => m.Assessments)
            .HasForeignKey(r => r.MeasurementId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne(r => r.Patient).WithMany()
            .HasForeignKey(r => r.PatientId).OnDelete(DeleteBehavior.NoAction);
    }
}
