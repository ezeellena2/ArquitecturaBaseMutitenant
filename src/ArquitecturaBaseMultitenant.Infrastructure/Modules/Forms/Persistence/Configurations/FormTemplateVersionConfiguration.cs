using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using FormsUniqueKeys = ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence.UniqueKeys;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

internal sealed class FormTemplateVersionConfiguration : IEntityTypeConfiguration<FormTemplateVersion>
{
    public void Configure(EntityTypeBuilder<FormTemplateVersion> builder)
    {
        builder.ToTable("FormTemplateVersions", Schemas.Platform);
        builder.HasKey(version => version.Id);
        builder.HasOne<FormTemplate>().WithMany().HasForeignKey(version => version.TemplateId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(version => version.Snapshot).HasColumnType("jsonb");
        builder.Property(version => version.Name).HasMaxLength(FormsTextLimits.FormName);
        builder.Property(version => version.ContentHash).HasMaxLength(FormsTextLimits.ContentHash);
        builder.Property(version => version.PublishedByUserId).HasColumnName("PublishedBy");
        builder.Property(version => version.Reason).HasMaxLength(TextLimits.Description);
        builder.HasIndex(version => new { version.TemplateId, version.Number }).IsUnique()
            .HasDatabaseName(FormsUniqueKeys.FormTemplateVersionNumber);
        builder.HasIndex(version => new { version.TemplateId, version.PublishedAtUtc, version.Id });
        // FormTemplates agrega el índice trigram sobre el nombre publicado y protege las versiones contra cambios y borrados.
    }
}
