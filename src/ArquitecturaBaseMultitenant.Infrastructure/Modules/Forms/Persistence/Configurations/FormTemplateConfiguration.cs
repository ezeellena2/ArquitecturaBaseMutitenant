using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using FormsForeignKeys = ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence.ForeignKeys;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

internal sealed class FormTemplateConfiguration : IEntityTypeConfiguration<FormTemplate>
{
    public void Configure(EntityTypeBuilder<FormTemplate> builder)
    {
        builder.ToTable("FormTemplates", Schemas.Platform);
        builder.HasKey(template => template.Id);
        builder.HasOne<FormTemplateCategory>().WithMany().HasForeignKey(template => template.CategoryId)
            .HasConstraintName(FormsForeignKeys.FormTemplateCategory).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FormTemplateCategory>().WithMany().HasForeignKey(template => template.PublishedCategoryId)
            .HasConstraintName(FormsForeignKeys.FormTemplatePublishedCategory).OnDelete(DeleteBehavior.Restrict);
        builder.Property(template => template.Draft).HasColumnType("jsonb");
        builder.Property(template => template.Name).HasMaxLength(FormsTextLimits.FormName);
        builder.Property(template => template.State).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        builder.Property(template => template.RetirementReason).HasMaxLength(TextLimits.Description);
        builder.HasIndex(template => new { template.Name, template.Id });
        builder.HasIndex(template => new { template.State, template.Id });
        builder.HasIndex(template => new { template.LastPublishedAtUtc, template.Id });
        // El índice trigram por nombre se agrega en FormTemplates.
    }
}
