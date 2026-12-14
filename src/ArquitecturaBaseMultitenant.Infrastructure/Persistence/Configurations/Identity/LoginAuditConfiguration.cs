using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Configurations.Identity;

/// <summary>Mapea intentos de ingreso con resultado y código estable de fallo. Permite consultar la actividad por cuenta sin persistir el código enviado.</summary>
internal sealed class LoginAuditConfiguration : IEntityTypeConfiguration<LoginAudit>
{
    public void Configure(EntityTypeBuilder<LoginAudit> builder)
    {
        builder.ToTable("LoginAudits", Schemas.Identity);
        builder.HasKey(audit => audit.Id);
        builder.Property(audit => audit.Method).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        builder.Property(audit => audit.FailureCode).HasMaxLength(TextLimits.ShortName);
        // El último ingreso de una cuenta ordena por fecha y Id: con el Id en la clave, la búsqueda por cuenta no ordena nada y
        // PostgreSQL nunca prefiere recorrer todo IX_LoginAudits_OccurredAtUtc_Id hacia atrás (KAN-852).
        builder.HasIndex(audit => new { audit.UserId, audit.OccurredAtUtc, audit.Id });
        builder.HasIndex(audit => new { audit.OccurredAtUtc, audit.Id });
        builder.HasOne<Infrastructure.Identity.ApplicationUser>().WithMany()
            .HasForeignKey(audit => audit.UserId).OnDelete(DeleteBehavior.Restrict);
        foreach (var property in builder.Metadata.GetProperties())
        {
            property.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
        }
    }
}
