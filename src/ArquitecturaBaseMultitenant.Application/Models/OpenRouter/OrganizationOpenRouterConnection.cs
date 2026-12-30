using ArquitecturaBaseMultitenant.Application.Models.Platform;

namespace ArquitecturaBaseMultitenant.Application.Models.OpenRouter;

/// <summary>Estado de la organización activa. La versión cero identifica la ausencia de conexión.</summary>
internal sealed record OrganizationOpenRouterConnection(Guid OrganizationId, uint Version, string? ProtectedKey = null,
    DateTime? ChangedAtUtc = null, DateTime? LastTestedAtUtc = null, bool? LastTestSucceeded = null)
{
    public override string ToString() => nameof(OrganizationOpenRouterConnection);
}

/// <summary>Candidata temporal protegida. Solo la misma sesión y el mismo período pueden confirmarla.</summary>
internal sealed record OrganizationOpenRouterConnectionProof(Guid Id, OrganizationOpenRouterActor Actor, uint Version,
    string ProtectedKey, DateTime TestedAtUtc, OpenRouterKeyValidity Validity)
{
    public override string ToString() => nameof(OrganizationOpenRouterConnectionProof);
}
