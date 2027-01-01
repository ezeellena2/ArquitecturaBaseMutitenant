using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Limits = ArquitecturaBaseMultitenant.Domain.Helpdesk.HelpdeskSettingsLimits;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Configurations;

/// <summary>Protege la fila única de Plataforma, los rangos configurables y el orden de los plazos de conservación.</summary>
internal sealed class HelpdeskSettingsConfiguration : IEntityTypeConfiguration<HelpdeskSettings>
{
    public void Configure(EntityTypeBuilder<HelpdeskSettings> builder)
    {
        builder.ToTable("HelpdeskSettings", Schemas.Platform, table =>
        {
            table.HasCheckConstraint("CK_HelpdeskSettings_Singleton", $"\"Id\" = '{HelpdeskSettings.SingletonIdValue}'");
            table.HasCheckConstraint("CK_HelpdeskSettings_RequestsPerHour",
                $"\"RequestsPerHour\" BETWEEN {Limits.MinRequestsPerHour} AND {Limits.MaxRequestsPerHour}");
            table.HasCheckConstraint("CK_HelpdeskSettings_MaxCaptures",
                $"\"MaxCaptures\" BETWEEN {Limits.MinCaptures} AND {Limits.MaxCaptures}");
            table.HasCheckConstraint("CK_HelpdeskSettings_MaxCaptureMegabytes",
                $"\"MaxCaptureMegabytes\" BETWEEN {Limits.MinCaptureMegabytes} AND {Limits.MaxCaptureMegabytes}");
            table.HasCheckConstraint("CK_HelpdeskSettings_ConfirmationDays",
                $"\"ConfirmationDays\" BETWEEN {Limits.MinConfirmationDays} AND {Limits.MaxConfirmationDays}");
            table.HasCheckConstraint("CK_HelpdeskSettings_DailyIncidentLimit",
                $"\"DailyIncidentLimit\" >= {Limits.MinDailyIncidentLimit}");
            table.HasCheckConstraint("CK_HelpdeskSettings_ClosedRetentionDays",
                $"\"ClosedRetentionDays\" BETWEEN {Limits.MinClosedRetentionDays} AND {Limits.MaxClosedRetentionDays}");
            table.HasCheckConstraint("CK_HelpdeskSettings_InactiveRetentionDays",
                $"\"InactiveRetentionDays\" BETWEEN {Limits.MinInactiveRetentionDays} AND {Limits.MaxInactiveRetentionDays}");
            table.HasCheckConstraint("CK_HelpdeskSettings_RetentionOrder", "\"InactiveRetentionDays\" >= \"ClosedRetentionDays\"");
        });
        builder.Property(row => row.ConfirmationDays).HasDefaultValue(Limits.DefaultConfirmationDays);
        // El cero explícito debe persistirse aun en el primer guardado. Las versiones anteriores omiten la columna.
        builder.Property(row => row.DailyIncidentLimit).HasDefaultValue(Limits.DefaultDailyIncidentLimit).HasSentinel(-1);
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Id).ValueGeneratedNever();
    }
}
