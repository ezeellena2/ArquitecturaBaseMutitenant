using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.ReferenceData;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TenantEntity = ArquitecturaBaseMultitenant.Domain.Tenancy.Tenant;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Configurations.Platform;

/// <summary>Registro central de las pruebas usadas. El índice único resuelve dos confirmaciones simultáneas.</summary>
internal sealed class ModuleTrialConfiguration : IEntityTypeConfiguration<ModuleTrial>
{
    public void Configure(EntityTypeBuilder<ModuleTrial> builder)
    {
        builder.ToTable("ModuleTrials", Schemas.Platform);
        builder.HasKey(row => row.Id);
        builder.Property(row => row.FeatureKey).HasMaxLength(TextLimits.ShortName);
        builder.HasOne<TenantEntity>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ReferenceTimeZone>().WithMany().HasForeignKey(row => row.TimeZoneId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(row => new { row.TenantId, row.FeatureKey }).IsUnique().HasDatabaseName(UniqueKeys.ModuleTrial);
    }
}
