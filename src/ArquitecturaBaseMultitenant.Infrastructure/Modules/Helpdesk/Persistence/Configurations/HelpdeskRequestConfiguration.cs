using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Configurations;

/// <summary>Pedido interno, sin vínculos a cuentas de otra base. La autoría siempre conserva el período o se borra entera.</summary>
internal sealed class HelpdeskRequestConfiguration : IEntityTypeConfiguration<HelpdeskRequest>
{
    public void Configure(EntityTypeBuilder<HelpdeskRequest> builder)
    {
        builder.ToTable("HelpdeskRequests", Schemas.Tenant, table =>
        {
            table.HasCheckConstraint("CK_HelpdeskRequests_Author",
                """("AuthorId" IS NULL) = ("AuthorPeriodId" IS NULL) AND ("CredentialId" IS NULL OR "AuthorId" IS NULL)""");
            table.HasCheckConstraint("CK_HelpdeskRequests_Private",
                $"\"Visibility\" <> '{nameof(HelpdeskVisibility.Private)}' OR \"Origin\" IN ('{nameof(HelpdeskRequestOrigin.Web)}', '{nameof(HelpdeskRequestOrigin.WhatsApp)}')");
        });
        builder.Property(item => item.ConversationRevision).HasDefaultValue(0L);
        builder.Property(item => item.Episode).HasDefaultValue(Guid.Empty);
        builder.HasKey(item => new { item.TenantId, item.Id });
        builder.HasOne<Domain.Tenancy.Tenant>().WithMany().HasForeignKey(item => item.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(item => item.Type).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        builder.Property(item => item.Status).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        builder.Property(item => item.DeliveryState).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        builder.Property(item => item.Origin).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        builder.Property(item => item.Visibility).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        // HelpdeskSimilarSearch mantiene el índice GIN de título y detalle que EF no representa.
        builder.Property(item => item.Title).HasMaxLength(HelpdeskRequest.TitleMaxLength).IsRequired();
        builder.Property(item => item.Description).HasMaxLength(TextLimits.LongText).IsRequired();
        builder.Property(item => item.ScreenPath).HasMaxLength(TextLimits.WebAddress);
        builder.Property(item => item.LastTraceId).HasMaxLength(TextLimits.ShortName);
        builder.HasIndex(item => new { item.TenantId, item.CreatedAtUtc, item.Id });
        builder.HasIndex(item => new { item.LastChangedAtUtc, item.TenantId, item.Id });
        builder.HasIndex(item => new { item.ClosedAtUtc, item.TenantId, item.Id })
            .HasFilter("\"ClosedAtUtc\" IS NOT NULL AND \"RefreshPendingSinceUtc\" IS NULL");
        builder.HasIndex(item => new { item.TenantId, item.NextAttemptAtUtc, item.Id })
            .HasFilter("\"NextAttemptAtUtc\" IS NOT NULL");
        builder.HasIndex(item => new { item.TenantId, item.Title, item.Id });
        builder.HasIndex(item => new { item.TenantId, item.JiraKey, item.Id });
        builder.HasIndex(item => new { item.TenantId, item.Status, item.Id });
        builder.HasIndex(item => new { item.TenantId, item.Type, item.Id });
        builder.HasIndex(item => new { item.TenantId, item.AuthorId, item.CreatedAtUtc, item.Id });
        builder.HasIndex(item => new { item.TenantId, item.CredentialId, item.CreatedAtUtc, item.Id });
        builder.HasIndex(item => new { item.TenantId, item.JiraId }).IsUnique().HasFilter("\"JiraId\" IS NOT NULL");
    }
}
