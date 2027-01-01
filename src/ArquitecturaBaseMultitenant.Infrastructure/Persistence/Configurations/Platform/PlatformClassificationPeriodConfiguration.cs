using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Configurations.Platform;

/// <summary>Una fila por período de Plataforma aun cuando cambian los topes o el origen del pedido.</summary>
internal sealed class PlatformClassificationPeriodConfiguration : IEntityTypeConfiguration<PlatformClassificationPeriod>
{
    public void Configure(EntityTypeBuilder<PlatformClassificationPeriod> builder)
    {
        builder.ToTable("PlatformClassificationPeriods", Schemas.Platform);
        builder.HasKey(row => new { row.StartUtc, row.Monthly });
        builder.Property(row => row.Currency).HasMaxLength(CurrencyCode.Length);
        builder.Property(row => row.Spent).HasPrecision(29, 12);
        builder.Property(row => row.Held).HasPrecision(29, 12);
    }
}
