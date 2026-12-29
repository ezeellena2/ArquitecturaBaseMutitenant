using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Configurations;

/// <summary>Índices de la bandeja y de localización de señales en la base central.</summary>
internal sealed class HelpdeskTicketConfiguration : IEntityTypeConfiguration<HelpdeskTicket>
{
    public void Configure(EntityTypeBuilder<HelpdeskTicket> builder)
    {
        builder.ToTable("HelpdeskTickets", Schemas.Platform);
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Title).HasMaxLength(HelpdeskRequest.TitleMaxLength);
        builder.Property(row => row.Type).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        builder.Property(row => row.Origin).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        builder.Property(row => row.Status).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        builder.Property(row => row.DeliveryState).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        builder.HasIndex(row => new { row.CreatedAtUtc, row.Id });
        builder.HasIndex(row => new { row.OrganizationId, row.CreatedAtUtc, row.Id });
        builder.HasIndex(row => new { row.Title, row.Id });
        builder.HasIndex(row => new { row.Status, row.Id });
        builder.HasIndex(row => new { row.Type, row.Id });
        builder.HasIndex(row => new { row.JiraKey, row.Id });
        builder.HasIndex(row => new { row.DeliveryState, row.CreatedAtUtc, row.Id });
        builder.HasIndex(row => row.JiraId).IsUnique().HasFilter("\"JiraId\" IS NOT NULL");
    }
}
