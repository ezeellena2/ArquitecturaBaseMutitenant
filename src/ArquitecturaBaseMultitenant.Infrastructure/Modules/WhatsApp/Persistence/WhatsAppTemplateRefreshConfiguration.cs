using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

internal sealed class WhatsAppTemplateRefreshConfiguration : IEntityTypeConfiguration<WhatsAppTemplateRefresh>
{
    public void Configure(EntityTypeBuilder<WhatsAppTemplateRefresh> builder)
    {
        builder.ToTable("WhatsAppTemplateRefreshes", Schemas.Identity);
        builder.HasKey(value => value.Id);
        builder.Property(value => value.WabaId).HasMaxLength(WhatsAppTextLimits.MetaIdentifier).IsRequired();
        builder.HasIndex(value => value.WabaId).IsUnique();
    }
}
