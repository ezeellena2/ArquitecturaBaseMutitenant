using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using FormsForeignKeys = ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence.ForeignKeys;
using FormsUniqueKeys = ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence.UniqueKeys;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

/// <summary>
/// Carpeta privada de formularios y catálogos (E26). La búsqueda sin acentos por <c>Name</c> usa el índice GIN trigram
/// <c>IX_FormFolders_Search_Name</c>, creado en SQL por la migración <c>FormFolders</c>.
/// </summary>
internal sealed class FormFolderConfiguration : IEntityTypeConfiguration<FormFolder>
{
    public void Configure(EntityTypeBuilder<FormFolder> builder)
    {
        builder.ToTable("FormFolders", Schemas.Tenant, table =>
        {
            table.HasCheckConstraint("CK_FormFolders_IsRoot", "\"IsRoot\" = (\"ParentFolderId\" IS NULL)");
            table.HasCheckConstraint("CK_FormFolders_ParentIsRoot",
                "(\"ParentFolderId\" IS NULL AND \"ParentIsRoot\" IS NULL) OR (\"ParentFolderId\" IS NOT NULL AND \"ParentIsRoot\" IS TRUE)");
            table.HasCheckConstraint("CK_FormFolders_NoSelfParent", "\"ParentFolderId\" IS DISTINCT FROM \"Id\"");
        });
        builder.HasKey(folder => new { folder.TenantId, folder.Id });
        builder.HasOne<Domain.Tenancy.Tenant>().WithMany().HasForeignKey(folder => folder.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
        // La migración SQL agrega además el AK (TenantId, Id, IsRoot) y el FK de 3 columnas contra el padre raíz;
        // en el modelo EF se modela por (TenantId, ParentFolderId) -> (TenantId, Id) para que IsRoot sea mutable al mover.
        builder.HasOne<FormFolder>().WithMany()
            .HasForeignKey(folder => new { folder.TenantId, folder.ParentFolderId })
            .HasPrincipalKey(parent => new { parent.TenantId, parent.Id })
            .HasConstraintName(FormsForeignKeys.FormFolderParent)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Property(folder => folder.Name).HasMaxLength(FormsTextLimits.FolderName).IsRequired();
        builder.Property(folder => folder.NameNormalized).HasMaxLength(FormsTextLimits.FolderName).IsRequired();
        builder.Property(folder => folder.Icon).HasMaxLength(FormsTextLimits.FolderIcon);
        builder.Property(folder => folder.SystemKey).HasMaxLength(FormsTextLimits.FolderSystemKey);
        builder.HasIndex(folder => new { folder.TenantId, folder.SystemKey })
            .IsUnique()
            .HasDatabaseName(FormsUniqueKeys.FormFolderSystemKey)
            .HasFilter("\"SystemKey\" IS NOT NULL");
        builder.HasIndex(folder => new { folder.TenantId, folder.ParentFolderId, folder.NameNormalized })
            .IsUnique()
            .AreNullsDistinct(false)
            .HasDatabaseName(FormsUniqueKeys.FormFolderName);
        builder.HasIndex(folder => new { folder.TenantId, folder.ParentFolderId, folder.Name, folder.Id });
    }
}
