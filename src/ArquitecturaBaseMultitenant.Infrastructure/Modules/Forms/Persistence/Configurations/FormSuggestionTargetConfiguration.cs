using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

internal sealed class FormSuggestionTargetConfiguration : IEntityTypeConfiguration<FormSuggestionTarget>
{
    public void Configure(EntityTypeBuilder<FormSuggestionTarget> builder)
    {
        builder.ToTable("FormSuggestionTargets", Schemas.Tenant);
        builder.HasKey(target => new { target.TenantId, target.SuggestionSetId, target.SuggestionId });
        builder.HasOne<FormSuggestionSet>().WithMany()
            .HasForeignKey(target => new { target.TenantId, target.SourceDefinitionId, target.SuggestionSetId })
            .HasPrincipalKey(set => new { set.TenantId, set.DefinitionId, set.Id }).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(target => new { target.TenantId, target.DestinationDefinitionId, target.SuggestionSetId });
    }
}
