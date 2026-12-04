using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using FormsUniqueKeys = ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence.UniqueKeys;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

/// <summary>
/// Una publicación de formulario en el canal (E14, §3): una por versión y a lo sumo una abierta por definición
/// (<c>UniqueKeys.FormPublicationOpen</c>).
/// </summary>
internal sealed class FormPublicationConfiguration : IEntityTypeConfiguration<FormPublication>
{
    public void Configure(EntityTypeBuilder<FormPublication> builder)
    {
        builder.ToTable("FormPublications", Schemas.Tenant);
        builder.HasKey(publication => new { publication.TenantId, publication.Id });
        builder.Ignore(publication => publication.IsOpen);
        builder.HasOne<Domain.Tenancy.Tenant>().WithMany().HasForeignKey(publication => publication.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FormDefinition>().WithMany().HasForeignKey(publication => new { publication.TenantId, publication.DefinitionId })
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<FormVersion>().WithMany()
            .HasForeignKey(publication => new { publication.TenantId, publication.DefinitionId, publication.VersionId })
            .HasPrincipalKey(version => new { version.TenantId, version.DefinitionId, version.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.Property(publication => publication.State).HasConversion<string>().HasMaxLength(TextLimits.ShortName).IsRequired();
        builder.Property(publication => publication.ErrorCode).HasMaxLength(FormsTextLimits.PublicationErrorCode);
        builder.Property(publication => publication.Issues).HasColumnType("jsonb");
        builder.Property(publication => publication.FlowName).HasMaxLength(FormsTextLimits.FlowName);
        builder.HasIndex(publication => new { publication.TenantId, publication.VersionId })
            .IsUnique()
            .HasDatabaseName(FormsUniqueKeys.FormPublicationVersion);
        builder.HasIndex(publication => new { publication.TenantId, publication.DefinitionId })
            .IsUnique()
            .HasDatabaseName(FormsUniqueKeys.FormPublicationOpen)
            .HasFilter($"\"State\" NOT IN ('{nameof(FormPublicationState.Published)}', '{nameof(FormPublicationState.Failed)}')");
        builder.HasIndex(publication => new { publication.TenantId, publication.DefinitionId, publication.RequestedAtUtc, publication.Id });
    }
}
