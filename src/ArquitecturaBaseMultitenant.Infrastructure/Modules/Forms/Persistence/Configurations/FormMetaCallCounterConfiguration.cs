using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

/// <summary>Contador global por organización y minuto en <c>platform.FormMetaCallCounters</c> (E14, §3).</summary>
internal sealed class FormMetaCallCounterConfiguration : IEntityTypeConfiguration<FormMetaCallCounter>
{
    public void Configure(EntityTypeBuilder<FormMetaCallCounter> builder)
    {
        builder.ToTable("FormMetaCallCounters", Schemas.Platform);
        builder.HasKey(counter => new { counter.TenantId, counter.MinuteUtc });
    }
}
