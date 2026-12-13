using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Configurations;

internal sealed class AssistantDocumentWorkResultConfiguration : IEntityTypeConfiguration<AssistantDocumentWorkResult>
{
    public void Configure(EntityTypeBuilder<AssistantDocumentWorkResult> builder)
    {
        builder.ToTable("AssistantDocumentWorkResults", Schemas.Tenant);
        builder.HasKey(row => new { row.TenantId, row.Id });
        builder.HasOne<Domain.Tenancy.Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(row => row.ProtectedResult).IsRequired();
    }
}
