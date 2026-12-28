using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TenantEntity = ArquitecturaBaseMultitenant.Domain.Tenancy.Tenant;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Configurations.Platform;

/// <summary>Pedidos globales. Solo uno puede esperar por módulo y organización, aun desde dos réplicas.</summary>
internal sealed class ModuleRequestConfiguration : IEntityTypeConfiguration<ModuleRequest>
{
    public void Configure(EntityTypeBuilder<ModuleRequest> builder)
    {
        builder.ToTable("ModuleRequests", Schemas.Platform);
        builder.HasKey(row => row.Id);
        builder.Property(row => row.FeatureKey).HasMaxLength(TextLimits.ShortName);
        builder.Property(row => row.State).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        builder.Property(row => row.Reason).HasMaxLength(TextLimits.Description);
        builder.Property(row => row.PublicReason).HasMaxLength(TextLimits.Description);
        builder.HasOne<TenantEntity>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(row => new { row.TenantId, row.FeatureKey }).IsUnique()
            .HasFilter("\"State\" = 'Pending'").HasDatabaseName(UniqueKeys.PendingModuleRequest);
        builder.HasIndex(row => new { row.TenantId, row.FeatureKey, row.RequestedAtUtc, row.Id });
        builder.HasIndex(row => new { row.State, row.RequestedAtUtc, row.Id });
        builder.HasIndex(row => new { row.State, row.Id });
        builder.HasIndex(row => new { row.RequestedAtUtc, row.Id });
    }
}
