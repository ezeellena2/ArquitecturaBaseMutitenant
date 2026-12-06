using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using FormsUniqueKeys = ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence.UniqueKeys;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

/// <summary>
/// Un dato de las personas de la organización (E16, §Datos): privado y con RLS. El nombre y la clave son únicos por organización,
/// también entre los dados de baja (<c>UniqueKeys</c>): el servicio los valida antes, bajo el bloqueo de las definiciones, y el
/// índice queda de respaldo. El catálogo va con FK compuesta a <c>FormCatalogs</c>, y el CHECK lo ata al tipo: solo uno de catálogo
/// lo tiene. Un índice <c>(TenantId, campo, Id)</c> por cada columna que ordena el listado; la clave ya tiene el suyo, único.
/// </summary>
internal sealed class FormPersonDataDefinitionConfiguration : IEntityTypeConfiguration<FormPersonDataDefinition>
{
    public void Configure(EntityTypeBuilder<FormPersonDataDefinition> builder)
    {
        builder.ToTable("FormPersonDataDefinitions", Schemas.Tenant, table => table.HasCheckConstraint(
            "CK_FormPersonDataDefinitions_CatalogId_Type",
            $"(\"Type\" = '{nameof(FormPersonDataType.Catalog)}') = (\"CatalogId\" IS NOT NULL)"));
        builder.HasKey(data => new { data.TenantId, data.Id });
        builder.HasOne<Domain.Tenancy.Tenant>().WithMany().HasForeignKey(data => data.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FormCatalog>().WithMany().HasForeignKey(data => new { data.TenantId, data.CatalogId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.Property(data => data.Name).HasMaxLength(FormsTextLimits.PersonDataName).IsRequired();
        builder.Property(data => data.NameNormalized).HasMaxLength(FormsTextLimits.PersonDataName).IsRequired();
        builder.Property(data => data.Key).HasMaxLength(FormsTextLimits.PersonDataKey).IsRequired();
        builder.Property(data => data.Type).HasConversion<string>().HasMaxLength(TextLimits.ShortName).IsRequired();
        builder.HasIndex(data => new { data.TenantId, data.NameNormalized }).IsUnique()
            .HasDatabaseName(FormsUniqueKeys.FormPersonDataName);
        builder.HasIndex(data => new { data.TenantId, data.Key }).IsUnique().HasDatabaseName(FormsUniqueKeys.FormPersonDataKey);
        builder.HasIndex(data => new { data.TenantId, data.Position, data.Id });
        builder.HasIndex(data => new { data.TenantId, data.Name, data.Id });
        builder.HasIndex(data => new { data.TenantId, data.Type, data.Id });
        builder.HasIndex(data => new { data.TenantId, data.IsActive, data.Id });
    }
}
