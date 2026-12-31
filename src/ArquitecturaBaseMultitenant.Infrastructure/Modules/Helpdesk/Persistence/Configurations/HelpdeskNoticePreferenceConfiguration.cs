using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Configurations;

/// <summary>La clave identifica las elecciones de la persona durante su pertenencia actual.</summary>
internal sealed class HelpdeskNoticePreferenceConfiguration : IEntityTypeConfiguration<HelpdeskNoticePreference>
{
    public void Configure(EntityTypeBuilder<HelpdeskNoticePreference> builder)
    {
        builder.ToTable("HelpdeskNoticePreferences", Schemas.Tenant);
        builder.HasKey(row => new { row.TenantId, row.UserId, row.PeriodId });
    }
}
