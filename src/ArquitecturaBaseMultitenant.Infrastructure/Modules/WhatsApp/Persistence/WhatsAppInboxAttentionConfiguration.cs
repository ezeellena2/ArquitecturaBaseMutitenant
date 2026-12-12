using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

internal sealed class WhatsAppInboxAttentionConfiguration : IEntityTypeConfiguration<WhatsAppInboxAttention>
{
    public void Configure(EntityTypeBuilder<WhatsAppInboxAttention> builder)
    {
        builder.ToTable("WhatsAppInboxAttention", Schemas.Tenant);
        builder.HasKey(row => new { row.TenantId, row.Id });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(row => row.CreatedAtUtc).HasDefaultValueSql("now()");
        builder.Property(row => row.Inbox).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        builder.Property(row => row.Mode).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        builder.Property(row => row.ReturnRule).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        builder.HasIndex(row => new { row.TenantId, row.Inbox }).IsUnique();
    }
}
