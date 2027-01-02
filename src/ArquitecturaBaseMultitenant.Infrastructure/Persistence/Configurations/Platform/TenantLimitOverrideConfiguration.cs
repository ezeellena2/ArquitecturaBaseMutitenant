using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Features;
using TenantEntity = ArquitecturaBaseMultitenant.Domain.Tenancy.Tenant;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Configurations.Platform;

/// <summary>Una excepción por organización y clave, en el plano comercial de Plataforma.</summary>
internal sealed class TenantLimitOverrideConfiguration : IEntityTypeConfiguration<TenantLimitOverride>
{
    public void Configure(EntityTypeBuilder<TenantLimitOverride> builder)
    {
        builder.ToTable("TenantLimitOverrides", Schemas.Platform);
        builder.HasKey(row => row.Id);
        builder.Property(row => row.LimitKey).HasMaxLength(TenantLimitOverride.MaxKeyLength);
        builder.Property(row => row.Value).HasPrecision(18, 4);
        builder.Property(row => row.Currency).HasColumnType("character(3)");
        builder.HasOne<Domain.ReferenceData.Currency>().WithMany().HasForeignKey(row => row.Currency).OnDelete(DeleteBehavior.Restrict);
        builder.Property(row => row.Reason).HasMaxLength(TextLimits.Description);
        builder.HasOne<TenantEntity>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(row => new { row.TenantId, row.LimitKey }).IsUnique();
    }
}
