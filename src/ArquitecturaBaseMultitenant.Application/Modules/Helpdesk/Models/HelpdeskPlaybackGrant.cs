using ArquitecturaBaseMultitenant.Application.Models.Files;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Alcance interno de reproducción. Nunca se toma del cuerpo ni de los parámetros del navegador.</summary>
internal sealed record HelpdeskPlaybackGrant(StoredFileReadTarget Target, HelpdeskPlaybackViewer Viewer, Guid SessionId, DateTime ExpiresAtUtc)
{
    public override string ToString() => nameof(HelpdeskPlaybackGrant);
}

/// <summary>El operador de Plataforma no tiene membresía. Su organización es la del ámbito auditado del pedido.</summary>
internal sealed record HelpdeskPlaybackViewer(Guid TenantId, Guid UserId, Guid? PeriodId)
{
    public override string ToString() => nameof(HelpdeskPlaybackViewer);
}
