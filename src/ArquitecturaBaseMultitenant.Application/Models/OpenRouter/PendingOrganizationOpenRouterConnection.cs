using ArquitecturaBaseMultitenant.Application.Models.Platform;

namespace ArquitecturaBaseMultitenant.Application.Models.OpenRouter;

/// <summary>Identidad acreditada en el servidor. Solo delimita la prueba y no otorga permisos.</summary>
public sealed record OrganizationOpenRouterProofScope(Guid UserId, Guid OrganizationId, Guid PeriodId, Guid SessionId)
{
    public override string ToString() => nameof(OrganizationOpenRouterProofScope);
}

/// <summary>Versión y candidata protegida de la organización. No es un contrato HTTP.</summary>
public sealed record PendingOrganizationOpenRouterConnection(Guid Id, OrganizationOpenRouterProofScope Scope,
    uint Version, string ProtectedKey, DateTime TestedAtUtc, OpenRouterKeyValidity Validity)
{
    public override string ToString() => nameof(PendingOrganizationOpenRouterConnection);
}
