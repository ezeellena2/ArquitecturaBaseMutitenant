using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Configurations.Identity;

/// <summary>El cierre de una sesión del navegador (KAN-739): solo el hash del identificador de la cookie y hasta cuándo vale.</summary>
internal sealed class ClosedBrowserSessionConfiguration : IEntityTypeConfiguration<ClosedBrowserSession>
{
    public void Configure(EntityTypeBuilder<ClosedBrowserSession> builder)
    {
        builder.ToTable("ClosedBrowserSessions", Schemas.Identity);
        builder.HasKey(session => session.Id);
        builder.Property(session => session.SessionIdHash).HasMaxLength(TextLimits.Description).IsRequired();
        builder.HasIndex(session => session.SessionIdHash).IsUnique();
        builder.HasIndex(session => session.KeepUntilUtc);
    }
}
