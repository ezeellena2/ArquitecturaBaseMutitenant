using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using FormsUniqueKeys = ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence.UniqueKeys;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

/// <summary>
/// Un formulario de la organización y su borrador editable (E14, §3). La búsqueda sin acentos por <c>Name</c> usa el índice GIN
/// trigram <c>IX_FormDefinitions_Search_Name</c>, creado en SQL por la migración <c>FormDefinitions</c>. Borrarlo es lógico (E17): el
/// filtro <c>SoftDelete</c> lo saca de las lecturas, y el índice único del prefijo no se filtra, así su prefijo queda reservado.
/// </summary>
internal sealed class FormDefinitionConfiguration : IEntityTypeConfiguration<FormDefinition>
{
    public void Configure(EntityTypeBuilder<FormDefinition> builder)
    {
        builder.ToTable("FormDefinitions", Schemas.Tenant);
        builder.HasKey(form => new { form.TenantId, form.Id });
        builder.HasOne<Domain.Tenancy.Tenant>().WithMany().HasForeignKey(form => form.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Property(form => form.Name).HasMaxLength(FormsTextLimits.FormName).IsRequired();
        builder.Property(form => form.Icon).HasMaxLength(FormIcon.MaxLength);
        builder.Property(form => form.OfferWhen).HasMaxLength(TextLimits.Description);
        builder.Property(form => form.Prefix).HasMaxLength(FormsTextLimits.FormPrefix).IsRequired();
        builder.Property(form => form.Audience).HasConversion<string>().HasMaxLength(TextLimits.ShortName).IsRequired();
        builder.Property(form => form.AppOnly).HasDefaultValue(false);
        builder.Property(form => form.Draft).HasColumnType("jsonb").IsRequired();
        builder.HasIndex(form => new { form.TenantId, form.Prefix }).IsUnique().HasDatabaseName(FormsUniqueKeys.FormPrefix);
        builder.HasIndex(form => new { form.TenantId, form.Name, form.Id });
        builder.HasIndex(form => new { form.TenantId, form.ModifiedAtUtc, form.Id });
        builder.HasIndex(form => new { form.TenantId, form.CreatedAtUtc, form.Id });
        builder.HasIndex(form => new { form.TenantId, form.SourceTemplateId });
    }
}
