using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Configurations.Platform;

/// <summary>Un origen contable por operación. El cargo acreditado no es el importe reservado.</summary>
internal sealed class PlatformClassificationOfferConfiguration : IEntityTypeConfiguration<PlatformClassificationOffer>
{
    public void Configure(EntityTypeBuilder<PlatformClassificationOffer> builder)
    {
        builder.ToTable("PlatformClassificationOffers", Schemas.Platform);
        builder.HasKey(row => row.OperationId);
        builder.Property(row => row.OperationId).ValueGeneratedNever();
        builder.HasIndex(row => row.AttemptId).IsUnique();
        builder.HasIndex(row => row.Reference).IsUnique();
        builder.Property(row => row.Currency).HasMaxLength(CurrencyCode.Length);
        builder.Property(row => row.SourceChannel).HasMaxLength(TextLimits.ShortName);
        builder.Property(row => row.Model).HasMaxLength(TextLimits.Description);
        builder.Property(row => row.Provider).HasMaxLength(TextLimits.Description);
        builder.Property(row => row.Reference).HasMaxLength(TextLimits.Description).IsConcurrencyToken();
        builder.Property(row => row.GenerationId).HasMaxLength(PlatformClassificationOffer.MaxGenerationLength);
        builder.Property(row => row.Ceiling).HasPrecision(24, 12);
        builder.Property(row => row.Confirmed).HasPrecision(24, 12);
        builder.Property(row => row.Daily).HasPrecision(24, 12);
        builder.Property(row => row.Monthly).HasPrecision(24, 12);
    }
}
