using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Configurations;

internal sealed class AssistantPlatformSettingsConfiguration : IEntityTypeConfiguration<AssistantPlatformSettings>
{
    public void Configure(EntityTypeBuilder<AssistantPlatformSettings> builder)
    {
        builder.ToTable("AssistantPlatformSettings", Schemas.Platform);
        builder.HasKey(value => value.Id);
        builder.Property(value => value.MaxReplyLength).HasDefaultValue(AssistantAgentLimits.PlatformReplyLength);
        builder.Property(value => value.MaxRepliesPerDay).HasDefaultValue(AssistantAgentLimits.PlatformRepliesPerDay);
        builder.Property(value => value.MaxFormOffersPerDay).HasDefaultValue(AssistantAgentLimits.MaxCount);
        builder.Property(value => value.MaxConcurrentTurnsPerOrganization).HasDefaultValue(AssistantTurnPlaces.DefaultPerOrganization);
        builder.Property(value => value.MaxConcurrentPlatformKeyTurns).HasDefaultValue(AssistantTurnPlaces.DefaultPlatformKey);
        builder.Property(value => value.Effort).HasMaxLength(TextLimits.ShortName).IsRequired();
        builder.Property(value => value.MaskedKeySuffix).HasMaxLength(TextLimits.ShortName);
        builder.Property(value => value.Operations).HasColumnType("jsonb")
            .HasConversion(value => System.Text.Json.JsonSerializer.Serialize(value, (System.Text.Json.JsonSerializerOptions?)null),
                stored => System.Text.Json.JsonSerializer.Deserialize<AssistantOperationPolicy>(stored, (System.Text.Json.JsonSerializerOptions?)null));
        builder.Property(value => value.MaskedSpeechKeySuffix).HasMaxLength(TextLimits.ProviderKeySuffix);
        builder.OwnsOne(value => value.MonthlyOrganizationBudget, money =>
        {
            money.Property(value => value.Amount).HasColumnName("MonthlyOrganizationBudgetAmount").HasPrecision(18, 6);
            money.Property(value => value.Currency).HasColumnName("MonthlyOrganizationBudgetCurrency").HasMaxLength(CurrencyCode.Length)
                .HasConversion(value => value.Value, value => CurrencyCode.Create(value).Value);
        });
        builder.Navigation(value => value.MonthlyOrganizationBudget).IsRequired();
        builder.OwnsOne(value => value.MonthlyPersonalBudget, money =>
        {
            money.Property(value => value.Amount).HasColumnName("MonthlyPersonalBudgetAmount").HasPrecision(18, 6);
            money.Property(value => value.Currency).HasColumnName("MonthlyPersonalBudgetCurrency").HasMaxLength(CurrencyCode.Length)
                .HasConversion(value => value.Value, value => CurrencyCode.Create(value).Value);
        });
    }
}
