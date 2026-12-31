namespace ArquitecturaBaseMultitenant.Api.Modules.Helpdesk.Contracts;

/// <summary>Posición y tamaño de página solicitados al consultar incidentes de Plataforma.</summary>
public sealed record PlatformHelpdeskIncidentsHttpQuery(string? After, int? Limit)
{
    public override string ToString() => nameof(PlatformHelpdeskIncidentsHttpQuery);
}
