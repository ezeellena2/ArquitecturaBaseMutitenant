using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Configurations;

internal sealed class PlatformAssistantUsageDailyConfiguration : IEntityTypeConfiguration<PlatformAssistantUsageDaily>
{
    public void Configure(EntityTypeBuilder<PlatformAssistantUsageDaily> builder)
    {
        builder.ToTable("PlatformAssistantUsageDaily", Schemas.Platform);
        builder.HasKey(value => value.Id);
        builder.HasIndex(value => new { value.UserId, value.Day }).IsUnique();
        builder.OwnsOne(value => value.Cost, money => AssistantFinancialMapping.Money(money, "Cost"));
        builder.Navigation(value => value.Cost).IsRequired();
    }
}
