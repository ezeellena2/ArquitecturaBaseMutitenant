using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

internal sealed class FormTemplateUsageConfiguration : IEntityTypeConfiguration<FormTemplateUsage>
{
    public void Configure(EntityTypeBuilder<FormTemplateUsage> builder)
    {
        builder.ToTable("FormTemplateUsages", Schemas.Platform);
        builder.HasKey(usage => usage.TemplateId);
        builder.HasOne<FormTemplate>().WithMany().HasForeignKey(usage => usage.TemplateId).OnDelete(DeleteBehavior.Restrict);
    }
}
