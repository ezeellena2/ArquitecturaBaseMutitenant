using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Configurations.Platform;

/// <summary>Una fila por caso seguido. Solo referencias técnicas: el operador y su motivo están en el evento de seguridad.</summary>
internal sealed class WorkCaseFollowUpConfiguration : IEntityTypeConfiguration<WorkCaseFollowUp>
{
    public void Configure(EntityTypeBuilder<WorkCaseFollowUp> builder)
    {
        builder.ToTable("WorkCaseFollowUps", Schemas.Platform);
        builder.HasKey(row => row.Id);
        builder.Property(row => row.FunctionKey).HasMaxLength(TextLimits.ScheduledJobId);
        builder.Property(row => row.Outcome).HasConversion<string>().HasMaxLength(TextLimits.StorageKey);
        builder.Property(row => row.Revision).IsConcurrencyToken();
        builder.HasIndex(row => new { row.CaseId, row.FunctionKey }).IsUnique().HasDatabaseName(UniqueKeys.WorkCaseFollowUp);
        builder.HasIndex(row => row.UpdatedAtUtc);
    }
}
