using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Configurations.Platform;

/// <summary>El intento y la referencia contable son únicos en toda Plataforma, incluso entre organizaciones.</summary>
internal sealed class PlatformClassificationOperationConfiguration : IEntityTypeConfiguration<PlatformClassificationOperation>
{
    public void Configure(EntityTypeBuilder<PlatformClassificationOperation> builder)
    {
        builder.ToTable("PlatformClassificationOperations", Schemas.Platform);
        builder.HasKey(row => row.OperationId);
        builder.Property(row => row.OperationId).ValueGeneratedNever();
        builder.HasIndex(row => row.AttemptId).IsUnique();
        builder.HasIndex(row => row.Reference).IsUnique();
        builder.HasIndex(row => new { row.DayUtc, row.OperationId });
        builder.HasIndex(row => new { row.ActorId, row.DayUtc });
        builder.Property(row => row.Currency).HasMaxLength(CurrencyCode.Length);
        builder.Property(row => row.Reference).HasMaxLength(TextLimits.Description);
        builder.Property(row => row.Channel).HasMaxLength(TextLimits.ShortName);
        builder.Property(row => row.Model).HasMaxLength(TextLimits.Description);
        builder.Property(row => row.Maximum).HasPrecision(24, 12);
        builder.Property(row => row.Charge).HasPrecision(24, 12);
        builder.Property(row => row.DailyLimit).HasPrecision(24, 12);
        builder.Property(row => row.MonthlyLimit).HasPrecision(24, 12);
    }
}
