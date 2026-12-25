using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Idempotency;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Configurations.Tenant;

/// <summary>Mapea los vínculos transaccionales de idempotencia <c>DurableReference</c> de organización y espacio personal (ADR 0077 §3, KAN-457).</summary>
internal sealed class DurableIdempotencyBindingConfiguration : IEntityTypeConfiguration<DurableIdempotencyBinding>
{
    public void Configure(EntityTypeBuilder<DurableIdempotencyBinding> builder)
    {
        builder.HasBaseType((Type?)null);
        builder.ToTable("DurableIdempotencyBindings", Schemas.Tenant);
        builder.HasKey(row => new { row.TenantId, row.Id });
        builder.HasOne<Domain.Tenancy.Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        DurableIdempotencyBindingMapping.Configure(builder);
        builder.HasIndex(row => new { row.TenantId, row.OwnerUserId, row.Key })
            .IsUnique()
            .HasDatabaseName(UniqueKeys.DurableIdempotencyBinding);
        builder.HasIndex(row => new { row.CreatedAtUtc, row.TenantId, row.Id })
            .HasDatabaseName("IX_DurableIdempotencyBindings_CreatedAtUtc");
        // El de la purga de cada organización, por antigüedad.
        builder.HasIndex(row => new { row.TenantId, row.CreatedAtUtc, row.Id })
            .HasDatabaseName("IX_DurableIdempotencyBindings_TenantId_CreatedAtUtc");
    }
}

internal static class DurableIdempotencyBindingMapping
{
    public static void Configure<T>(EntityTypeBuilder<T> builder) where T : DurableIdempotencyBindingBase
    {
        builder.Property(row => row.Kind).HasMaxLength(TextLimits.IdempotencyKind).IsRequired();
        builder.Property(row => row.Route).HasMaxLength(TextLimits.IdempotencyRoute).IsRequired();
        builder.Property(row => row.BodyHash).HasMaxLength(TextLimits.IdempotencyBodyHash).IsRequired();
    }
}
