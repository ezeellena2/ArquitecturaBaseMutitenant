namespace ArquitecturaBaseMultitenant.Application.Models.Features;

/// <summary>Valores de una clave en una organización. Los vencimientos son instantes exclusivos.</summary>
public sealed record OrganizationModuleLimitRow(Guid OrganizationId, string Key,
    (ModuleLimitCeiling Limit, DateTime PaidThroughUtc, DateTime? GraceUntilUtc)? Plan,
    (ModuleLimitCeiling Limit, DateTime? ExpiresAtUtc)? Special);
