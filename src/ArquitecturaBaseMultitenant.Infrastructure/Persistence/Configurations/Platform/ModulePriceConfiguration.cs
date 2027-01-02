using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.ReferenceData;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Configurations.Platform;

/// <summary>Serie de precios que nunca se edita. La fecha civil identifica la revisión de cada módulo.</summary>
internal sealed class ModulePriceConfiguration : IEntityTypeConfiguration<ModulePrice>
{
    public void Configure(EntityTypeBuilder<ModulePrice> builder)
    {
        builder.ToTable("ModulePrices", Schemas.Platform);
        builder.HasKey(row => row.Id);
        builder.Property(row => row.FeatureKey).HasMaxLength(TextLimits.ShortName);
        builder.Property(row => row.Amount).HasPrecision(18, 2);
        builder.Property(row => row.Currency).HasColumnType("character(3)");
        builder.Property(row => row.Interval).HasMaxLength(TextLimits.ShortName);
        builder.Property(row => row.Limits).HasColumnType("jsonb");
        builder.Property(row => row.Reason).HasMaxLength(TextLimits.Description);
        builder.HasOne<Currency>().WithMany().HasForeignKey(row => row.Currency).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ReferenceTimeZone>().WithMany().HasForeignKey(row => row.TimeZoneId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(row => new { row.FeatureKey, row.StartsOn }).IsUnique();
        builder.HasIndex(row => new { row.FeatureKey, row.StartsAtUtc });
    }
}
