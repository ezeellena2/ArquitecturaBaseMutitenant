using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Configurations;

internal sealed class AssistantAgentConfiguration : IEntityTypeConfiguration<AssistantAgent>
{
    public void Configure(EntityTypeBuilder<AssistantAgent> builder)
    {
        builder.ToTable("AssistantAgents", Schemas.Tenant);
        builder.HasKey(value => new { value.TenantId, value.Id });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(value => value.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(value => value.Name).HasMaxLength(TextLimits.OrganizationName).IsRequired();
        builder.Property(value => value.Profile).HasColumnType("jsonb");
        builder.Property(value => value.Cases).HasColumnType("jsonb").IsRequired();
        builder.Property(value => value.Limits).HasColumnType("jsonb").IsRequired();
        builder.HasIndex(value => value.TenantId).IsUnique().HasFilter("\"IsPrimary\"");
    }
}
