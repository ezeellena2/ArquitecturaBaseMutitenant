using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Configurations.Platform;

/// <summary>Una fila por trabajo cuyo horario cambió un operador. Sin datos de personas ni de organizaciones.</summary>
internal sealed class ScheduledJobPolicyConfiguration : IEntityTypeConfiguration<ScheduledJobPolicy>
{
    public void Configure(EntityTypeBuilder<ScheduledJobPolicy> builder)
    {
        builder.ToTable("ScheduledJobPolicies", Schemas.Platform);
        builder.HasKey(policy => policy.JobId);
        builder.Property(policy => policy.JobId).HasMaxLength(TextLimits.ScheduledJobId);
        builder.Property(policy => policy.Mode).HasConversion<string>().HasMaxLength(TextLimits.StorageKey);
        builder.Property(policy => policy.Days).HasField("_days").UsePropertyAccessMode(PropertyAccessMode.Field).HasColumnType("integer[]").IsRequired();
        builder.Property(policy => policy.TimeZoneId).HasMaxLength(TextLimits.ScheduledJobId);
        // Además del bloqueo, una revisión vieja no puede pisar a la nueva.
        builder.Property(policy => policy.Revision).IsConcurrencyToken();
        builder.Ignore(policy => policy.Timetable);
        builder.Ignore(policy => policy.FollowsTimetable);
        builder.Ignore(policy => policy.ResumesAfterUtc);
    }
}
