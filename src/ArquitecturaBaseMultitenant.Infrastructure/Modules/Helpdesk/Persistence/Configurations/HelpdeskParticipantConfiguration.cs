using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Configurations;

/// <summary>La participación queda acotada al pedido y al período de la membresía.</summary>
internal sealed class HelpdeskParticipantConfiguration : IEntityTypeConfiguration<HelpdeskParticipant>
{
    public void Configure(EntityTypeBuilder<HelpdeskParticipant> builder)
    {
        builder.ToTable("HelpdeskParticipants", Schemas.Tenant);
        builder.Property(item => item.SeenRevision).HasDefaultValue(0L);
        builder.HasKey(item => new { item.TenantId, item.RequestId, item.UserId, item.PeriodId });
        builder.HasOne<HelpdeskRequest>().WithMany().HasForeignKey(item => new { item.TenantId, item.RequestId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(item => new { item.TenantId, item.UserId, item.PeriodId, item.RequestId });
    }
}
