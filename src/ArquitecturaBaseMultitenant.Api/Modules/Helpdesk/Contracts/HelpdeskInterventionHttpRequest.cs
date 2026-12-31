namespace ArquitecturaBaseMultitenant.Api.Modules.Helpdesk.Contracts;

/// <summary>Elección del operador sobre una lectura vigente de la bandeja.</summary>
public sealed record HelpdeskInterventionHttpRequest(string? Action, uint? Version, string? Key, string? Reason)
{
    public override string ToString() => nameof(HelpdeskInterventionHttpRequest);
}
