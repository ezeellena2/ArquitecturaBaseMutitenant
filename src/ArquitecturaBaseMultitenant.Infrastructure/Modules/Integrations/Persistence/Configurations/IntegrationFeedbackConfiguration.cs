using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations.Persistence.Configurations;

internal sealed class IntegrationFeedbackConfiguration : IEntityTypeConfiguration<IntegrationFeedback>
{
    public void Configure(EntityTypeBuilder<IntegrationFeedback> builder)
    {
        builder.ToTable("IntegrationFeedback", Schemas.Tenant);
        builder.HasKey(row => new { row.TenantId, row.Id });
        builder.HasOne<IntegrationCredential>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.CredentialId }).OnDelete(DeleteBehavior.Cascade);
        builder.Property(row => row.Kind).HasConversion<string>().HasMaxLength(TextLimits.ShortCode);
        builder.Property(row => row.Tool).HasMaxLength(IntegrationFeedback.ToolMaxLength);
        builder.Property(row => row.Detail).HasMaxLength(TextLimits.Description);
        builder.Property(row => row.TraceId).HasMaxLength(IntegrationFeedback.TraceMaxLength);
        builder.HasIndex(row => new { row.TenantId, row.CredentialId, row.CreatedAtUtc, row.Id })
            .HasDatabaseName("IX_IntegrationFeedback_CredentialFeed");
        builder.HasIndex(row => new { row.TenantId, row.CreatedAtUtc, row.Id });
        builder.HasIndex(row => new { row.CreatedAtUtc, row.TenantId });
    }
}
