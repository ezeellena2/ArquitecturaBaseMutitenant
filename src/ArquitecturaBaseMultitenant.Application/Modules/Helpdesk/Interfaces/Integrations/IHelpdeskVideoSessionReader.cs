using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;

/// <summary>Relee la sesión humana autenticada y vigente, nunca valores del cuerpo o del permiso de reproducción.</summary>
public interface IHelpdeskVideoSessionReader
{
    /// <summary>Nulo ante revocación, integración o sesión no verificable. Plataforma no hereda el ámbito transitorio del pedido.</summary>
    Task<HelpdeskVideoSession?> CurrentAsync(CancellationToken ct);
}
