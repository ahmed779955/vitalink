using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Vitalink.Domain.Entities;

namespace Vitalink.Infrastructure.Persistence.Configurations;

public class AlertConfiguration : IEntityTypeConfiguration<Alert>
{
    public void Configure(EntityTypeBuilder<Alert> b)
    {
        b.ToTable("Alerts", t =>
        {
            t.HasCheckConstraint("CK_Alerts_Severity", "[Severity] IN ('Warning','Critical')");
            t.HasCheckConstraint("CK_Alerts_Status", "[Status] IN ('Active','Acknowledged','Resolved','Cancelled','AutoClosed')");
            t.HasCheckConstraint("CK_Alerts_OccurrenceCount", "[OccurrenceCount] >= 1");
            t.HasCheckConstraint("CK_Alerts_ResolvedAfterOpened", "[ResolvedAt] IS NULL OR [ResolvedAt] >= [OpenedAt]");
        });
        b.HasKey(a => a.AlertId);
        b.Property(a => a.AlertId).ValueGeneratedNever(); // generated in code
        b.Property(a => a.AlertType).HasMaxLength(60).IsRequired();
        b.Property(a => a.Severity).HasConversion<string>().HasMaxLength(20);
        b.Property(a => a.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(a => a.TriggerKind).HasConversion<string>().HasMaxLength(20);
        b.Property(a => a.Message).HasMaxLength(500).IsRequired();
        // THE dedup rule: one open alert per patient+type, at the database level.
        b.HasIndex(a => new { a.PatientId, a.AlertType }).IsUnique()
            .HasFilter("[Status] IN ('Active','Acknowledged')");
        b.HasIndex(a => new { a.PatientId, a.Status, a.OpenedAt }).IsDescending(false, false, true);
        // UNIQUE (AlertId, PatientId): target of the HardwareCommands composite FK.
        b.HasIndex(a => new { a.AlertId, a.PatientId }).IsUnique();
        b.HasOne(a => a.Patient).WithMany(p => p.Alerts)
            .HasForeignKey(a => a.PatientId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne(a => a.TriggerAssessment).WithMany()
            .HasForeignKey(a => a.TriggerAssessmentId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne(a => a.LastAssessment).WithMany()
            .HasForeignKey(a => a.LastAssessmentId).OnDelete(DeleteBehavior.NoAction);
    }
}

public class AlertRecipientConfiguration : IEntityTypeConfiguration<AlertRecipient>
{
    public void Configure(EntityTypeBuilder<AlertRecipient> b)
    {
        b.ToTable("AlertRecipients");
        b.HasIndex(r => new { r.AlertId, r.UserId }).IsUnique();
        b.HasIndex(r => new { r.UserId, r.AlertId });
        b.HasOne(r => r.Alert).WithMany(a => a.Recipients)
            .HasForeignKey(r => r.AlertId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne(r => r.User).WithMany()
            .HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.NoAction);
    }
}

public class HardwareCommandConfiguration : IEntityTypeConfiguration<HardwareCommand>
{
    public void Configure(EntityTypeBuilder<HardwareCommand> b)
    {
        b.ToTable("HardwareCommands", t =>
        {
            t.HasCheckConstraint("CK_HardwareCommands_CommandType", "[CommandType] IN ('ActivateAlert','CancelAlert')");
            t.HasCheckConstraint("CK_HardwareCommands_Status", "[Status] IN ('Pending','Published','DeviceReceived','DeviceExecuted','Rejected','Failed','Expired','DeviceOffline')");
            t.HasCheckConstraint("CK_HardwareCommands_Expiry", "[ExpiresAt] > [CreatedAt]");
            t.HasCheckConstraint("CK_HardwareCommands_Attempts", "[AttemptCount] >= 0");
            t.HasCheckConstraint("CK_HardwareCommands_PayloadJson", "ISJSON([CommandPayload]) = 1");
        });
        b.HasKey(c => c.CommandId);
        b.Property(c => c.CommandId).ValueGeneratedNever();
        b.Property(c => c.CommandType).HasConversion<string>().HasMaxLength(30);
        b.Property(c => c.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(c => c.CommandPayload).HasColumnType("nvarchar(max)");
        b.Property(c => c.StatusDetail).HasMaxLength(500);
        // No duplicate physical action for the same alert on the same device while one is in flight.
        b.HasIndex(c => new { c.AlertId, c.DeviceId, c.CommandType }).IsUnique()
            .HasFilter("[Status] IN ('Pending','Published','DeviceReceived') AND [AlertId] IS NOT NULL");
        b.HasOne(c => c.Alert).WithMany(a => a.HardwareCommands)
            .HasForeignKey(c => c.AlertId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne(c => c.Device).WithMany()
            .HasForeignKey(c => c.DeviceId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne(c => c.Patient).WithMany()
            .HasForeignKey(c => c.PatientId).OnDelete(DeleteBehavior.NoAction);
    }
}
