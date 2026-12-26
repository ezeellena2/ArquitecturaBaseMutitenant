using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Configurations.Identity;

/// <summary>Mapea la cuenta global de ASP.NET Identity y sus datos de perfil y baja. El correo y teléfono son copias del método principal, no claves de búsqueda.</summary>
internal sealed class ApplicationUserConfiguration : IEntityTypeConfiguration<ApplicationUser>
{
    public void Configure(EntityTypeBuilder<ApplicationUser> builder)
    {
        builder.ToTable("AspNetUsers", Schemas.Identity);
        builder.HasKey(user => user.Id);
        builder.Property(user => user.FirstName).HasMaxLength(TextLimits.FirstName);
        builder.Property(user => user.LastName).HasMaxLength(TextLimits.LastName);
        builder.Property(user => user.DisplayName).HasMaxLength(TextLimits.PersonDisplayName);
        builder.Property(user => user.Culture).HasMaxLength(TextLimits.ShortName).IsRequired();
        builder.Property(user => user.TimeZoneId).HasMaxLength(TextLimits.ShortName).IsRequired();
        // La versión de «Tus datos» es un contador propio, no un xmin: solo el guardado del perfil la sube
        // (docs/rules/concurrencia.md).
        builder.Property(user => user.ProfileVersion).HasConversion<long>();
        builder.Property(user => user.Status).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        builder.Property(user => user.DeletionReason).HasMaxLength(TextLimits.Description);
        // Las bajas pedidas, en el orden en que las vuelve a avisar cada arranque (AccountDeletionRepository.ListScheduledAsync). Una cuenta
        // eliminada conserva su fecha: sin el filtro, cada búsqueda las recorría a todas.
        builder.HasIndex(user => new { user.DeletionScheduledForUtc, user.Id })
            .HasDatabaseName("IX_AspNetUsers_DeletionDue")
            .HasFilter("\"Status\" IN ('PendingDeletion', 'Suspended') AND \"DeletionScheduledForUtc\" IS NOT NULL");
        // Orden por nombre del listado global de cuentas de Plataforma, con desempate estable.
        builder.HasIndex(user => new { user.DisplayName, user.Id });
        builder.HasIndex(user => user.OperatorInvitationOutboxMessageId)
            .HasFilter("\"Status\" = 'Active' AND \"OperatorInvitationExpiresAtUtc\" IS NOT NULL AND \"OperatorInvitationOutboxMessageId\" IS NOT NULL");
    }
}
