using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

internal sealed class FormDocumentConfiguration : IEntityTypeConfiguration<FormDocument>
{
    private const string ReadPurpose = "ArquitecturaBaseMultitenant.Forms.FormDocument.Read.v1";
    private const string ProposedPurpose = "ArquitecturaBaseMultitenant.Forms.FormDocument.Proposed.v1";
    private const string ReviewedPurpose = "ArquitecturaBaseMultitenant.Forms.FormDocument.Reviewed.v1";
    private const string AuthoringPurpose = "ArquitecturaBaseMultitenant.Forms.FormDocument.Authoring.v1";

    public void Configure(EntityTypeBuilder<FormDocument> builder)
    {
        builder.ToTable("FormDocuments", Schemas.Tenant,
            table => table.HasCheckConstraint("CK_FormDocuments_FormVersion", "(\"DefinitionId\" IS NULL) = (\"VersionId\" IS NULL)"));
        builder.HasKey(document => new { document.TenantId, document.Id });
        builder.Property(document => document.Version).IsRowVersion();
        builder.HasIndex(document => new { document.TenantId, document.SourceMessageId, document.SourceRow }).IsUnique().AreNullsDistinct(false);
        builder.HasIndex(document => new { document.TenantId, document.DefinitionId, document.VersionId });
        builder.HasIndex(document => new { document.TenantId, document.DefinitionId, document.ReviewedAtUtc, document.Id })
            .HasDatabaseName("IX_FormDocuments_ReadingEvidence")
            .HasFilter("\"State\" = 'Confirmed' AND \"ReviewedAtUtc\" IS NOT NULL");
        builder.HasIndex(document => new { document.TenantId, document.DefinitionId, document.VersionId, document.ReviewedAtUtc, document.Id })
            .HasDatabaseName("IX_FormDocuments_ManualConfirmationHistory")
            .HasFilter("\"State\" = 'Confirmed' AND \"ReviewedByUserId\" IS NOT NULL AND \"ReviewedAtUtc\" IS NOT NULL");
        builder.HasIndex(document => new { document.TenantId, document.SenderUserId, document.Id }).HasFilter("\"SenderUserId\" IS NOT NULL");
        builder.HasIndex(document => new { document.TenantId, document.Sha256, document.CompanyId, document.Id })
            .HasFilter("\"Sha256\" IS NOT NULL");
        builder.HasIndex(document => new { document.TenantId, document.DefinitionId, document.CompanyId, document.DuplicateSignature })
            .HasFilter("\"DuplicateSignature\" IS NOT NULL AND \"DuplicateOfId\" IS NULL");
        builder.HasIndex(document => new { document.TenantId, document.FileId });
        builder.HasIndex(document => new { document.TenantId, document.CompanyId });
        builder.HasIndex(document => new { document.TenantId, document.ReceivedAtUtc, document.Id });
        builder.HasIndex(document => new { document.TenantId, document.DefinitionId, document.Id });
        builder.HasIndex(document => new { document.TenantId, document.BuiltDefinitionId })
            .HasFilter("\"BuiltDefinitionId\" IS NOT NULL");
        builder.HasIndex(document => new { document.TenantId, document.State, document.Id });
        builder.HasIndex(document => new { document.TenantId, document.Inbox, document.Id });
        builder.HasIndex(document => new { document.TenantId, document.CompanyId, document.Id });
        builder.HasIndex(document => new { document.TenantId, document.SenderContactId, document.Id });
        builder.HasIndex(document => new { document.TenantId, document.RecordId, document.Id });
        builder.HasIndex(document => new { document.TenantId, document.DeleteAtUtc, document.Id });
        builder.HasIndex(document => new { document.TenantId, document.FileId, document.Id });
        builder.HasIndex(document => new { document.TenantId, document.SimilarityKey, document.LastChangedAtUtc })
            .HasDatabaseName("IX_FormDocuments_Unclassified_Similarity").HasFilter("\"State\" = 'Unclassified' AND \"SimilarityKey\" IS NOT NULL");
        // La bandeja usa índices SQL de expresión para el orden del enum en ambos sentidos (FormDocumentStateOrder).
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(document => new { document.TenantId, document.FileId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Company>().WithMany().HasForeignKey(document => new { document.TenantId, document.CompanyId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FormDefinition>().WithMany().HasForeignKey(document => new { document.TenantId, document.BuiltDefinitionId })
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_FormDocuments_BuiltDefinition");
        builder.HasOne<FormVersion>().WithMany().HasForeignKey(document => new { document.TenantId, document.DefinitionId, document.VersionId })
            .HasPrincipalKey(version => new { version.TenantId, version.DefinitionId, version.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.Property(document => document.Inbox).HasConversion<string>().HasMaxLength(TextLimits.ShortCode);
        builder.Property(document => document.State).HasConversion<string>().HasMaxLength(TextLimits.ShortCode);
        builder.Property(document => document.StateBeforeDiscard).HasConversion<string>().HasMaxLength(TextLimits.ShortCode);
        builder.Property(document => document.UnreadReason).HasConversion<string>().HasMaxLength(TextLimits.ShortCode);
        builder.Property(document => document.DiscardReason).HasConversion<string>().HasMaxLength(TextLimits.ShortCode);
        builder.Property(document => document.Sha256).HasMaxLength(TextLimits.FileSha256);
        builder.Property(document => document.DuplicateSignature).HasMaxLength(FormsTextLimits.ContentHash);
        builder.Property(document => document.SimilarityKey).HasMaxLength(FormsTextLimits.ContentHash);
        builder.Property(document => document.ReadQuotaKeysJson).HasColumnType("jsonb");
        builder.Property(document => document.AuthoringProposal).HasColumnType("bytea")
            .HasConversion(value => ScopedProtectedText.Protect(AuthoringPurpose, ProtectedTextScope.Organization, value),
                value => ScopedProtectedText.Unprotect(AuthoringPurpose, ProtectedTextScope.Organization, value));
        builder.Property(document => document.ReviewedValues).HasColumnType("bytea")
            .HasConversion(value => ScopedProtectedText.Protect(ReviewedPurpose, ProtectedTextScope.Organization, value),
                value => ScopedProtectedText.Unprotect(ReviewedPurpose, ProtectedTextScope.Organization, value));
        builder.Property(document => document.Read).HasColumnType("bytea")
            .HasConversion(value => ScopedProtectedText.Protect(ReadPurpose, ProtectedTextScope.Organization, value),
                value => ScopedProtectedText.Unprotect(ReadPurpose, ProtectedTextScope.Organization, value));
        builder.Property(document => document.Proposed).HasColumnType("bytea")
            .HasConversion(value => ScopedProtectedText.Protect(ProposedPurpose, ProtectedTextScope.Organization, value),
                value => ScopedProtectedText.Unprotect(ProposedPurpose, ProtectedTextScope.Organization, value));
    }
}
