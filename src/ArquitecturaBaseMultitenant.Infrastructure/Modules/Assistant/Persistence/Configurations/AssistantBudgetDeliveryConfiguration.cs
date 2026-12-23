using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Configurations;

internal sealed class AssistantBudgetDeliveryConfiguration : IEntityTypeConfiguration<AssistantBudgetDelivery>
{
    public void Configure(EntityTypeBuilder<AssistantBudgetDelivery> builder)
    {
        builder.ToTable("AssistantBudgetDeliveries", Schemas.Platform);
        builder.HasKey(row => row.Id);
        builder.Property(row => row.DestinationKey).HasMaxLength(TextLimits.FileSha256);
        builder.Property(row => row.FinalStatus).HasConversion<string>().HasMaxLength(TextLimits.ShortCode);
        builder.HasIndex(row => row.MessageId).IsUnique();
        builder.HasIndex(row => new { row.AlertId, row.DestinationKey }).IsUnique();
        builder.HasOne<AssistantBudgetAlert>().WithMany().HasForeignKey(row => row.AlertId).OnDelete(DeleteBehavior.Restrict);
    }
}
