using ArquitecturaBaseMultitenant.Application.Common.Text;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>La persona indica la clave elegida, nunca el identificador interno del proveedor.</summary>
public sealed record HelpdeskInterventionRequest(string? Action, uint? Version, string? Key, string? Reason)
{
    public string? Reason { get; init; } = TextNormalizer.Clean(Reason);
    public override string ToString() => nameof(HelpdeskInterventionRequest);
}

public sealed record HelpdeskInterventionCandidate(string Key, DateTime CreatedAtUtc);

public sealed record HelpdeskInterventionResponse(string Action, uint Version, IReadOnlyList<HelpdeskInterventionCandidate> Candidates);
