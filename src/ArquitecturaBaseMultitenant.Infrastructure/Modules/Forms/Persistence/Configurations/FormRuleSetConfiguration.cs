using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

internal sealed class FormRuleSetConfiguration : IEntityTypeConfiguration<FormRuleSet>
{
    public void Configure(EntityTypeBuilder<FormRuleSet> builder)
    {
        builder.ToTable("FormRuleSets", Schemas.Tenant);
        builder.HasKey(row => new { row.TenantId, row.Id });
        builder.HasAlternateKey(row => new { row.TenantId, row.DefinitionId, row.Id });
        builder.HasOne<FormDefinition>().WithMany().HasForeignKey(row => new { row.TenantId, row.DefinitionId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.Property(row => row.RulesJson).HasColumnName("Rules").HasColumnType("jsonb").IsRequired();
        builder.Property(row => row.QuestionsJson).HasColumnName("Questions").HasColumnType("jsonb").IsRequired();
        builder.HasIndex(row => new { row.TenantId, row.DefinitionId, row.Revision }).IsUnique();
    }
}
