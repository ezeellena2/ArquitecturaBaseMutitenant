using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Configurations.Tenant;

/// <summary>Historial privado por período, sin vínculo físico a la membresía de la base central.</summary>
internal sealed class NoticeEntryConfiguration : IEntityTypeConfiguration<NoticeEntry>
{
    public void Configure(EntityTypeBuilder<NoticeEntry> builder)
    {
        builder.ToTable("NoticeEntries", Schemas.Tenant);
        builder.HasKey(entry => new { entry.TenantId, entry.Id });
        builder.Property(entry => entry.Kind).HasMaxLength(TextLimits.NotificationId).IsRequired();
        // Los índices de búsqueda sobre f_unaccent(lower(...)) de ambas etiquetas van en la migración.
        builder.Property(entry => entry.Label).IsRequired();
        builder.Property(entry => entry.SubjectLabel).IsRequired();
        builder.HasIndex(entry => new { entry.TenantId, entry.MembershipPeriodId, entry.Kind, entry.OccurrenceId })
            .IsUnique();
        builder.HasIndex(entry => new { entry.TenantId, entry.MembershipPeriodId, entry.OccurredAtUtc, entry.Id });
        builder.HasIndex(entry => entry.ExpiresAtUtc);
    }
}
