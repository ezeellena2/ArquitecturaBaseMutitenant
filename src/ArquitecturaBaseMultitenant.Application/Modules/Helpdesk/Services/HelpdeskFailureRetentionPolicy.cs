using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Decide sobre la relectura de la incidencia con la misma ventana de conservación de los pedidos.</summary>
internal static class HelpdeskFailureRetentionPolicy
{
    internal static bool Due(HelpdeskFailureKey expected, HelpdeskFailureRetentionRow current, HelpdeskRetentionWindow window) =>
        expected == current.Key && expected.OrganizationId != Guid.Empty && !string.IsNullOrWhiteSpace(expected.Fingerprint)
        && current.LastChangedAtUtc.Kind == DateTimeKind.Utc
        && (current.LastChangedAtUtc <= window.InactiveBeforeUtc
            || current.ClosedAtUtc is { Kind: DateTimeKind.Utc } closed && closed <= window.ClosedBeforeUtc
                && !current.Pending && (!current.Linked || window.Reconciled));
}
