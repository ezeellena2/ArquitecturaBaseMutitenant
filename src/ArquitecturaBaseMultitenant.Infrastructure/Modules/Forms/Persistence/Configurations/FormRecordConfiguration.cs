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
        builder.HasOne<FormRuleSet>().WithMany()
            .HasForeignKey(record => new { record.TenantId, record.DefinitionId, record.RuleSetId })
            .HasPrincipalKey(rules => new { rules.TenantId, rules.DefinitionId, rules.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FormRecord>().WithMany()
            .HasForeignKey(record => new { record.TenantId, record.CorrectionOfRecordId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FormRecord>().WithMany()
            .HasForeignKey(record => new { record.TenantId, record.SuggestedByRecordId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(record => new { record.TenantId, record.SuggestedByRecordId })
            .HasFilter("\"SuggestedByRecordId\" IS NOT NULL");
        builder.HasOne<FormDocument>().WithMany()
            .HasForeignKey(record => new { record.TenantId, record.SourceDocumentId })
            .HasConstraintName("FK_FormRecords_SourceDocument")
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(record => new { record.TenantId, record.SourceDocumentId })
            .HasFilter("\"SourceDocumentId\" IS NOT NULL");
        builder.Property(record => record.SourceKey).HasMaxLength(FormsTextLimits.RecordSourceKey).IsRequired();
        builder.Property(record => record.Channel).HasMaxLength(TextLimits.ShortName).IsRequired();
        builder.Property(record => record.RespondentKind).HasConversion<string>().HasMaxLength(TextLimits.ShortName).IsRequired();
        builder.Property(record => record.State).HasConversion<string>().HasMaxLength(TextLimits.ShortName)
            .HasDefaultValue(FormRecordState.Received).IsRequired();
        builder.Property(record => record.CorrectionReason).HasMaxLength(FormApprovalTask.MaxReasonLength);
        builder.Property(record => record.VoidReason).HasMaxLength(FormApprovalTask.MaxReasonLength);
        builder.Property(record => record.RespondentCompanyIds).HasColumnType("uuid[]").IsRequired();
        builder.Property(record => record.HiddenFieldIds).HasColumnType("uuid[]").HasDefaultValueSql("ARRAY[]::uuid[]").IsRequired();
        builder.HasIndex(record => new { record.TenantId, record.DefinitionId, record.Number })
            .IsUnique()
            .HasFilter("\"SupersededAtUtc\" IS NULL")
            .HasDatabaseName(FormsUniqueKeys.FormRecordNumber);
        builder.HasIndex(record => new { record.TenantId, record.SourceKey })
            .IsUnique()
            .HasDatabaseName(FormsUniqueKeys.FormRecordSourceKey);
        builder.HasIndex(record => new { record.TenantId, record.RespondentUserId })
            .HasFilter("\"RespondentUserId\" IS NOT NULL");
        // La cuenta va primero: la baja pregunta en qué organizaciones está, y adentro de una se buscan las dos por igualdad.
        builder.HasIndex(record => new { record.LocationAccountId, record.TenantId })
            .HasFilter("\"LocationAccountId\" IS NOT NULL");
        builder.HasIndex(record => new { record.TenantId, record.DefinitionId, record.SubmittedAtUtc, record.Id });
        builder.HasIndex(record => new { record.TenantId, record.DefinitionId, record.State, record.Id })
            .HasFilter("\"SupersededAtUtc\" IS NULL");
        builder.HasIndex(record => new { record.TenantId, record.DefinitionId, record.RespondentUserId });
        builder.HasIndex(record => new { record.TenantId, record.DefinitionId, record.RespondentContactId });
        builder.HasIndex(record => record.RespondentCompanyIds).HasMethod("gin");
    }
}
