using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

internal sealed class FormAuthoringOutcomeConfiguration : IEntityTypeConfiguration<FormAuthoringOutcome>
{
    public void Configure(EntityTypeBuilder<FormAuthoringOutcome> builder)
    {
        builder.ToTable("FormAuthoringOutcomes", Schemas.Tenant, table =>
            table.HasCheckConstraint("CK_FormAuthoringOutcomes_Kind", "\"Kind\" IN ('Form', 'Catalog', 'CatalogImport')"));
        builder.HasKey(row => new { row.TenantId, row.Id });
        builder.HasIndex(row => new { row.TenantId, row.RequestedByUserId });
        builder.Property(row => row.Id).HasColumnName("ProposalId");
        builder.Property(row => row.Kind).HasConversion<string>().HasMaxLength(TextLimits.ShortName).IsRequired();
        builder.Property(row => row.Provenance).HasColumnType("jsonb").IsRequired();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}
