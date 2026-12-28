using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Models.Platform;

/// <summary>Una fila de la bandeja global. Los motivos internos nunca se proyectan para la organización.</summary>
public sealed record PlatformModuleRequestRow(Guid Id, Guid TenantId, string OrganizationName, string? OrganizationSlug,
    TenantStatus OrganizationStatus, string Key, bool Offered, ModuleRequestState State, ModuleRequestActor RequestedBy,
    DateTime RequestedAtUtc, ModuleRequestActor? DecidedBy, DateTime? DecidedAtUtc, string? Reason, string? PublicReason,
    DateOnly? ExpiresOn, ModulePreviousDecision? Previous, uint Version, IReadOnlyList<TenantFeatureRow> Grants);

/// <summary>Destino de una decisión. El escritor relee el pedido después de tomar los bloqueos.</summary>
public sealed record ModuleRequestTargetRow(Guid TenantId, string Key);
