using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

internal sealed class FormPdfDesignRevisionConfiguration : IEntityTypeConfiguration<FormPdfDesignRevision>
{
    public void Configure(EntityTypeBuilder<FormPdfDesignRevision> builder)
    {
        builder.ToTable("FormPdfDesigns", Schemas.Tenant);
        builder.HasKey(row => new { row.TenantId, row.Id });
        builder.HasAlternateKey(row => new { row.TenantId, row.DefinitionId, row.Id });
        builder.HasOne<FormDefinition>().WithMany().HasForeignKey(row => new { row.TenantId, row.DefinitionId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.Property(row => row.DesignJson).HasColumnName("Design").HasColumnType("jsonb").IsRequired();
        builder.HasIndex(row => new { row.TenantId, row.DefinitionId, row.Revision }).IsUnique();
    }
}
