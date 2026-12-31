using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Configurations;

/// <summary>Una salida por confirmación y una entrada por comentario, dentro del pedido de la organización.</summary>
internal sealed class HelpdeskMessageConfiguration : IEntityTypeConfiguration<HelpdeskMessage>
{
    public void Configure(EntityTypeBuilder<HelpdeskMessage> builder)
    {
        builder.ToTable("HelpdeskMessages", Schemas.Tenant, table =>
        {
            table.HasCheckConstraint("CK_HelpdeskMessages_Author",
                """("AuthorId" IS NULL) = ("AuthorPeriodId" IS NULL) AND (NOT "FromSupport" OR "AuthorId" IS NULL)""");
            table.HasCheckConstraint("CK_HelpdeskMessages_Fact",
                """("FromSupport" = ("FactRevision" IS NOT NULL)) AND (NOT "FromSupport" OR "CommentId" IS NOT NULL)""");
        });
        builder.HasKey(item => new { item.TenantId, item.Id });
        builder.HasOne<HelpdeskRequest>().WithMany().HasForeignKey(item => new { item.TenantId, item.RequestId })
            .OnDelete(DeleteBehavior.Cascade);
        builder.Property(item => item.IsJoin).HasDefaultValue(false);
        builder.Property(item => item.CommentId).HasMaxLength(TextLimits.ShortName);
        builder.Property(item => item.DeliveryState).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        builder.HasIndex(item => new { item.TenantId, item.RequestId, item.CreatedAtUtc, item.Id });
        builder.HasIndex(item => new { item.TenantId, item.AuthorId, item.AuthorPeriodId });
        builder.HasIndex(item => new { item.TenantId, item.RequestId, item.CommentId })
            .IsUnique().HasFilter("\"CommentId\" IS NOT NULL");
        builder.HasIndex(item => new { item.TenantId, item.RequestId, item.Resolution })
            .IsUnique().HasFilter("\"Resolution\" IS NOT NULL");
    }
}
