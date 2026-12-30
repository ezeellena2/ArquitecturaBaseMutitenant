using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>El plazo máximo sin movimientos prevalece incluso si la lectura externa está pendiente o falló.</summary>
public readonly record struct HelpdeskRetentionWindow(DateTime InactiveBeforeUtc, DateTime ClosedBeforeUtc, bool Reconciled)
{
    public static HelpdeskRetentionWindow From(HelpdeskSettingsResponse? settings, DateTime nowUtc, bool reconciled) =>
        new(nowUtc.AddDays(-(settings?.InactiveRetentionDays ?? HelpdeskSettingsLimits.DefaultInactiveRetentionDays)),
            nowUtc.AddDays(-(settings?.ClosedRetentionDays ?? HelpdeskSettingsLimits.DefaultClosedRetentionDays)), reconciled);

    public bool Expired(HelpdeskRequest row) => row.LastChangedAtUtc <= InactiveBeforeUtc
        || row.ClosedAtUtc <= ClosedBeforeUtc && row.RefreshPendingSinceUtc is null
            && row.DeliveryState != HelpdeskDeliveryState.Stopped && (Reconciled || row.JiraId is null);
}
