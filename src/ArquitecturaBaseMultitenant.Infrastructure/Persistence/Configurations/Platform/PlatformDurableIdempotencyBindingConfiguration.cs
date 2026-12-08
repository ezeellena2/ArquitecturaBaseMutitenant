using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Idempotency;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Configurations.Tenant;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Configurations.Platform;

/// <summary>Mapea los vínculos transaccionales de idempotencia <c>DurableReference</c> de Plataforma o sin organización (ADR 0077 §3, KAN-457).</summary>
internal sealed class PlatformDurableIdempotencyBindingConfiguration : IEntityTypeConfiguration<PlatformDurableIdempotencyBinding>
{
    public void Configure(EntityTypeBuilder<PlatformDurableIdempotencyBinding> builder)
    {
        builder.HasBaseType((Type?)null);
        builder.ToTable("PlatformDurableIdempotencyBindings", Schemas.Platform);
        builder.HasKey(row => row.Id);
        DurableIdempotencyBindingMapping.Configure(builder);
        builder.HasIndex(row => new { row.OwnerUserId, row.Key })
            .IsUnique()
            .HasDatabaseName(UniqueKeys.PlatformDurableIdempotencyBinding);
        builder.HasIndex(row => new { row.CreatedAtUtc, row.Id })
            .HasDatabaseName("IX_PlatformDurableIdempotencyBindings_CreatedAtUtc");
    }
}
