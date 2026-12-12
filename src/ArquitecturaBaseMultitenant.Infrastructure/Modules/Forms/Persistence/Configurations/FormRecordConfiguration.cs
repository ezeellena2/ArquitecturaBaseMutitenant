using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using FormsUniqueKeys = ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence.UniqueKeys;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

/// <summary>
/// Una respuesta numerada de un formulario (E14, §3): <c>CK_FormRecords_Respondent</c> ata el identificador al tipo de quien
/// respondió (<c>Member</c> o <c>Contact</c>), permitiendo que la baja de cuenta deje <c>RespondentUserId</c> en <c>null</c>.
/// </summary>
internal sealed class FormRecordConfiguration : IEntityTypeConfiguration<FormRecord>
{
    public void Configure(EntityTypeBuilder<FormRecord> builder)
    {
        builder.ToTable("FormRecords", Schemas.Tenant, table =>
            table.HasCheckConstraint("CK_FormRecords_Respondent",
                $"(\"RespondentKind\" = '{nameof(FormRespondentKind.Member)}' AND \"RespondentContactId\" IS NULL) OR (\"RespondentKind\" = '{nameof(FormRespondentKind.Contact)}' AND \"RespondentUserId\" IS NULL AND \"RespondentContactId\" IS NOT NULL)"));
        builder.HasKey(record => new { record.TenantId, record.Id });
        builder.HasOne<Domain.Tenancy.Tenant>().WithMany().HasForeignKey(record => record.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FormDefinition>().WithMany().HasForeignKey(record => new { record.TenantId, record.DefinitionId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FormVersion>().WithMany()
            .HasForeignKey(record => new { record.TenantId, record.DefinitionId, record.VersionId })
            .HasPrincipalKey(version => new { version.TenantId, version.DefinitionId, version.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.Property(record => record.SourceKey).HasMaxLength(FormsTextLimits.RecordSourceKey).IsRequired();
        builder.Property(record => record.Channel).HasMaxLength(TextLimits.ShortName).IsRequired();
        builder.Property(record => record.RespondentKind).HasConversion<string>().HasMaxLength(TextLimits.ShortName).IsRequired();
        builder.Property(record => record.RespondentCompanyIds).HasColumnType("uuid[]").IsRequired();
        builder.Property(record => record.HiddenFieldIds).HasColumnType("uuid[]").HasDefaultValueSql("ARRAY[]::uuid[]").IsRequired();
        builder.HasIndex(record => new { record.TenantId, record.DefinitionId, record.Number })
            .IsUnique()
            .HasDatabaseName(FormsUniqueKeys.FormRecordNumber);
        builder.HasIndex(record => new { record.TenantId, record.SourceKey })
            .IsUnique()
            .HasDatabaseName(FormsUniqueKeys.FormRecordSourceKey);
        builder.HasIndex(record => new { record.TenantId, record.RespondentUserId })
            .HasFilter("\"RespondentUserId\" IS NOT NULL");
        builder.HasIndex(record => new { record.TenantId, record.LocationAccountId })
            .HasFilter("\"LocationAccountId\" IS NOT NULL");
        builder.HasIndex(record => new { record.TenantId, record.DefinitionId, record.SubmittedAtUtc, record.Id });
        builder.HasIndex(record => new { record.TenantId, record.DefinitionId, record.RespondentUserId });
        builder.HasIndex(record => new { record.TenantId, record.DefinitionId, record.RespondentContactId });
        builder.HasIndex(record => record.RespondentCompanyIds).HasMethod("gin");
    }
}
