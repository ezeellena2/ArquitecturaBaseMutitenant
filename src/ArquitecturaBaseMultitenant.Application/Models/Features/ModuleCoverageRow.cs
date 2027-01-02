namespace ArquitecturaBaseMultitenant.Application.Models.Features;

/// <summary>Referencia a la revisión aceptada que cubre a esta organización, también durante la gracia.</summary>
public sealed record ModuleCoverageRow(Guid OrganizationId, string FeatureKey, Guid PriceId, DateTime PaidThroughUtc,
    DateTime? GraceUntilUtc);

/// <summary>Excepción privada con su propio vencimiento, independiente del período cubierto.</summary>
public sealed record ModuleOverrideRow(Guid OrganizationId, ModuleLimitCeiling Limit, DateTime? ExpiresAtUtc);
