using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Repositories;

/// <summary>El mismo bloqueo protege el cambio, la proyección y su retiro aunque todavía no exista una fila.</summary>
internal static class HelpdeskIncidentLocks
{
    internal static string For(HelpdeskFailureKey key) => $"helpdesk:incident:{key.OrganizationId:N}:{key.Fingerprint}";
}
