using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Configurations.Platform;

/// <summary>El número global de corrida es la clave del historial sin datos personales ni de organización.</summary>
internal sealed class ScheduledJobRunConfiguration : IEntityTypeConfiguration<ScheduledJobRun>
{
    public void Configure(EntityTypeBuilder<ScheduledJobRun> builder)
    {
        builder.ToTable("ScheduledJobRuns", Schemas.Platform);
        builder.HasKey(run => run.Number);
        builder.Property(run => run.Number).UseIdentityByDefaultColumn();
        builder.Property(run => run.JobId).HasMaxLength(TextLimits.ScheduledJobId);
        builder.Property(run => run.Origin).HasConversion<string>().HasMaxLength(TextLimits.StorageKey);
        builder.Property(run => run.Outcome).HasConversion<string>().HasMaxLength(TextLimits.StorageKey);
        builder.Property(run => run.Reason).HasConversion<string>().HasMaxLength(TextLimits.StorageKey);
        builder.HasIndex(run => new { run.JobId, run.StartedAtUtc, run.Number });
        builder.HasIndex(run => new { run.StartedAtUtc, run.Number })
            .HasFilter(""" "Outcome" IN ('Failed', 'Partial', 'Running') OR "Reason" = 'KeyRingMismatch' """);
        builder.HasIndex(run => new { run.FinishedAtUtc, run.Number })
            .HasFilter(""" "FinishedAtUtc" IS NOT NULL """);
    }
}
