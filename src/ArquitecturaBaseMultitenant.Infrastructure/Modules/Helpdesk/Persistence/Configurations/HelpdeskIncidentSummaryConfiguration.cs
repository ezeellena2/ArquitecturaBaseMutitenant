using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Configurations;

/// <summary>La bandeja solo consulta columnas visibles y siempre bajo el aislamiento de su organización.</summary>
internal sealed class HelpdeskIncidentSummaryConfiguration : IEntityTypeConfiguration<HelpdeskIncidentSummary>
{
    public void Configure(EntityTypeBuilder<HelpdeskIncidentSummary> builder)
    {
        builder.ToTable("HelpdeskIncidentSummaries", Schemas.Tenant);
        builder.HasKey(row => new { row.TenantId, row.Id });
        builder.Property(row => row.Status).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        builder.Property(row => row.Reference).HasMaxLength(TextLimits.ShortName);
        builder.HasIndex(row => new { row.TenantId, row.OccurredAtUtc, row.Id });
        builder.HasIndex(row => new { row.TenantId, row.Status, row.Id });
        builder.HasIndex(row => new { row.TenantId, row.Reference, row.Id });
    }
}
