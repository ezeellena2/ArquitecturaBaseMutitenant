using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using FormsUniqueKeys = ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence.UniqueKeys;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

/// <summary>Una versión sellada e inmutable de un formulario (E14, §3).</summary>
internal sealed class FormVersionConfiguration : IEntityTypeConfiguration<FormVersion>
{
    public void Configure(EntityTypeBuilder<FormVersion> builder)
    {
        builder.ToTable("FormVersions", Schemas.Tenant);
        builder.HasKey(version => new { version.TenantId, version.Id });
        builder.HasAlternateKey(version => new { version.TenantId, version.DefinitionId, version.Id });
        builder.HasOne<Domain.Tenancy.Tenant>().WithMany().HasForeignKey(version => version.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FormDefinition>().WithMany().HasForeignKey(version => new { version.TenantId, version.DefinitionId })
            .OnDelete(DeleteBehavior.Cascade);
        builder.Property(version => version.Name).HasMaxLength(FormsTextLimits.FormName).IsRequired();
        builder.Property(version => version.Audience).HasConversion<string>().HasMaxLength(TextLimits.ShortName).IsRequired();
        builder.Property(version => version.AppOnly).HasDefaultValue(false);
        builder.Property(version => version.PublishedWithoutNumber).HasDefaultValue(false);
        builder.Property(version => version.QuestionsJson).HasColumnName("Questions").HasColumnType("jsonb").IsRequired();
        builder.Property(version => version.ReadingJson).HasColumnName("Reading").HasColumnType("jsonb");
        builder.Property(version => version.TitlesJson).HasColumnName("Titles").HasColumnType("jsonb");
        builder.Property(version => version.SubmitLabel).HasMaxLength(FormsTextLimits.SubmitLabel).IsRequired();
        builder.Property(version => version.ContentHash).HasMaxLength(FormsTextLimits.ContentHash).IsRequired();
        builder.HasIndex(version => new { version.TenantId, version.DefinitionId, version.Number })
            .IsUnique()
            .HasDatabaseName(FormsUniqueKeys.FormVersionNumber);
    }
}
