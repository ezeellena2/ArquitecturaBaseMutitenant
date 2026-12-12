using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

internal sealed class FormSuggestionSetConfiguration : IEntityTypeConfiguration<FormSuggestionSet>
{
    public void Configure(EntityTypeBuilder<FormSuggestionSet> builder)
    {
        builder.ToTable("FormSuggestionSets", Schemas.Tenant);
        builder.HasKey(row => new { row.TenantId, row.Id });
        builder.HasAlternateKey(row => new { row.TenantId, row.DefinitionId, row.Id });
        builder.HasOne<FormDefinition>().WithMany().HasForeignKey(row => new { row.TenantId, row.DefinitionId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.Property(row => row.SuggestionsJson).HasColumnName("Suggestions").HasColumnType("jsonb").IsRequired();
        builder.Property(row => row.EditorSnapshotJson).HasColumnName("EditorSnapshot").HasColumnType("jsonb").IsRequired();
        builder.HasIndex(row => new { row.TenantId, row.DefinitionId, row.Revision }).IsUnique();
    }
}
