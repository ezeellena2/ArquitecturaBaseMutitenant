using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

/// <summary>Permiso privado por cuenta y método. Una baja del teléfono conserva solo la terminación para Mi cuenta.</summary>
internal sealed class WhatsAppMemberAssistantAccessConfiguration : IEntityTypeConfiguration<WhatsAppMemberAssistantAccess>
{
    public void Configure(EntityTypeBuilder<WhatsAppMemberAssistantAccess> builder)
    {
        builder.ToTable("WhatsAppMemberAssistantAccesses", Schemas.Tenant);
        builder.HasKey(row => new { row.TenantId, row.Id });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(row => row.Ending).HasMaxLength(WhatsAppMemberAssistantAccess.EndingLength).IsRequired();
        builder.Property(row => row.NoticeVersion).HasMaxLength(TextLimits.ShortName).IsRequired();
        builder.HasIndex(row => new { row.TenantId, row.UserId, row.PhoneId }).IsUnique();
    }
}
