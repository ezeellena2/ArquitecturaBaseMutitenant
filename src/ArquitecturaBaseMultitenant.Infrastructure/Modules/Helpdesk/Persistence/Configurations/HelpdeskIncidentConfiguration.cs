using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Configurations;

/// <summary>Un índice por ámbito y huella. PostgreSQL también trata como iguales las dos organizaciones nulas.</summary>
internal sealed class HelpdeskIncidentConfiguration : IEntityTypeConfiguration<HelpdeskIncident>
{
    public void Configure(EntityTypeBuilder<HelpdeskIncident> builder)
    {
        builder.ToTable("HelpdeskIncidents", Schemas.Platform);
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Status).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        builder.Property(row => row.Fingerprint).HasMaxLength(TextLimits.FileSha256);
        builder.Property(row => row.Reference).HasMaxLength(TextLimits.ShortName);
        builder.HasIndex(row => new { row.OrganizationId, row.Fingerprint }).IsUnique().AreNullsDistinct(false);
        builder.HasIndex(row => row.JiraId).IsUnique().HasFilter("\"JiraId\" IS NOT NULL");
        builder.HasIndex(row => new { row.OrganizationId, row.OccurredAtUtc, row.Id });
        builder.HasIndex(row => new { row.OccurredAtUtc, row.Id });
        builder.HasIndex(row => new { row.LastChangedAtUtc, row.Id });
        builder.HasIndex(row => new { row.OrganizationId, row.Id }, "IX_HelpdeskIncidents_Pending")
            .HasFilter("\"UnverifiedSinceUtc\" IS NOT NULL OR \"PendingMessageId\" IS NOT NULL OR \"JiraId\" IS NULL");
        builder.HasIndex(row => row.Id).HasFilter("\"SummaryPending\"");
        builder.HasIndex(row => new { row.ClosedAtUtc, row.Id }).HasFilter("\"ClosedAtUtc\" IS NOT NULL");
    }
}
