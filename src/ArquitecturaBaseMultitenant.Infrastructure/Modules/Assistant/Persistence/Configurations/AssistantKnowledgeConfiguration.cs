using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Configurations;

internal sealed class AssistantKnowledgeConfiguration : IEntityTypeConfiguration<AssistantKnowledge>
{
    public void Configure(EntityTypeBuilder<AssistantKnowledge> builder)
    {
        builder.ToTable("AssistantKnowledge", Schemas.Tenant);
        builder.HasKey(value => new { value.TenantId, value.Id });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(value => value.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(value => value.Sections).HasColumnType("jsonb").IsRequired();
        builder.HasIndex(value => value.TenantId).IsUnique();
    }
}
