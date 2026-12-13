using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

internal sealed class FormDocumentCorrectionConfiguration : IEntityTypeConfiguration<FormDocumentCorrection>
{
    private const string ProposedPurpose = "ArquitecturaBaseMultitenant.Forms.FormDocumentCorrection.Proposed.v1";
    private const string ConfirmedPurpose = "ArquitecturaBaseMultitenant.Forms.FormDocumentCorrection.Confirmed.v1";

    public void Configure(EntityTypeBuilder<FormDocumentCorrection> builder)
    {
        builder.ToTable("FormDocumentCorrections", Schemas.Tenant, table =>
            table.HasCheckConstraint("CK_FormDocumentCorrections_ValuePair", "\"Proposed\" IS NOT NULL OR \"Confirmed\" IS NOT NULL"));
        builder.HasKey(row => new { row.TenantId, row.Id });
        builder.HasOne<FormDocument>().WithMany().HasForeignKey(row => new { row.TenantId, row.DocumentId }).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(row => new { row.TenantId, row.DefinitionId, row.CorrectedAtUtc, row.Id })
            .HasDatabaseName("IX_FormDocCorrections_DefinitionDate");
        builder.Property(row => row.Proposed).HasColumnType("bytea")
            .HasConversion(value => ScopedProtectedText.Protect(ProposedPurpose, ProtectedTextScope.Organization, value),
                value => ScopedProtectedText.Unprotect(ProposedPurpose, ProtectedTextScope.Organization, value));
        builder.Property(row => row.Confirmed).HasColumnType("bytea")
            .HasConversion(value => ScopedProtectedText.Protect(ConfirmedPurpose, ProtectedTextScope.Organization, value),
                value => ScopedProtectedText.Unprotect(ConfirmedPurpose, ProtectedTextScope.Organization, value));
    }
}
