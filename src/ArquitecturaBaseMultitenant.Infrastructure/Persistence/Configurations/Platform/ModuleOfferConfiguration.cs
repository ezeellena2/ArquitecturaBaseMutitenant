using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Configurations.Platform;

/// <summary>Oferta única por módulo instalado. La organización no interviene en la decisión.</summary>
internal sealed class ModuleOfferConfiguration : IEntityTypeConfiguration<ModuleOffer>
{
    public void Configure(EntityTypeBuilder<ModuleOffer> builder)
    {
        builder.ToTable("ModuleOffers", Schemas.Platform);
        builder.HasKey(row => row.Id);
        builder.Property(row => row.FeatureKey).HasMaxLength(TextLimits.ShortName);
        builder.Property(row => row.AllowsRequest).HasDefaultValue(true).HasSentinel(true);
        builder.Property(row => row.Reason).HasMaxLength(TextLimits.Description);
        builder.HasIndex(row => row.FeatureKey).IsUnique().HasDatabaseName(UniqueKeys.ModuleOffer);
    }
}
