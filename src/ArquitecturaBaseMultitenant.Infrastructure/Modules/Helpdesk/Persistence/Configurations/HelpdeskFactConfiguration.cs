using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Configurations;

/// <summary>Una novedad por origen y por posición en el pedido, incluso si la respuesta se retiró después.</summary>
internal sealed class HelpdeskFactConfiguration : IEntityTypeConfiguration<HelpdeskFact>
{
    public void Configure(EntityTypeBuilder<HelpdeskFact> builder)
    {
        builder.ToTable("HelpdeskFacts", Schemas.Tenant, table =>
            table.HasCheckConstraint("CK_HelpdeskFacts_Revision", "\"Revision\" > 0"));
        builder.HasKey(item => new { item.TenantId, item.Id });
        builder.HasOne<HelpdeskRequest>().WithMany().HasForeignKey(item => new { item.TenantId, item.RequestId })
            .OnDelete(DeleteBehavior.Cascade);
        builder.Property(item => item.Kind).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        builder.Property(item => item.SourceId).HasMaxLength(TextLimits.ShortName).IsRequired();
        builder.HasIndex(item => new { item.TenantId, item.RequestId, item.SourceId }).IsUnique();
        builder.HasIndex(item => new { item.TenantId, item.RequestId, item.Revision }).IsUnique();
    }
}
