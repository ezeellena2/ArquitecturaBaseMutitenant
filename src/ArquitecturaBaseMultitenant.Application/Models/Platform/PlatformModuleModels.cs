using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Models.Platform;

/// <summary>Catálogo y pedidos de Plataforma. Los motivos internos solo se devuelven al operador autorizado.</summary>
public sealed record PlatformModuleResponse(string Key, string Name, string Description, bool Offered, int OrganizationsOn,
    int PendingRequests, uint Version, ModuleOfferChange? LastChange)
{
    public bool AllowsRequest { get; init; } = true;
    public bool AllowsTrial { get; init; }
}
public sealed record ModuleOfferChange(DateTime AtUtc, ModuleRequestActor By, string Reason);
public sealed record ModuleRequestActor(Guid Id, string? Name);
public sealed record ModulePreviousDecision(ModuleRequestState State, DateTime DecidedAtUtc, string? Reason,
    string? PublicReason, DateOnly? ExpiresOn);
public sealed record PlatformModuleRequestResponse(Guid Id, Guid TenantId, string OrganizationName,
    string OrganizationSlug, TenantStatus OrganizationStatus, string Key, string ModuleName, bool Offered,
    ModuleRequestState State, ModuleRequestActor RequestedBy, DateTime RequestedAtUtc, ModuleRequestActor? DecidedBy,
    DateTime? DecidedAtUtc, string? Reason, string? PublicReason, DateOnly? ExpiresOn, bool On, DateOnly? EndsOn,
    ModulePreviousDecision? Previous, uint Version, IReadOnlyList<string> Can);

public sealed record ListModuleRequestsRequest : PagedRequest
{
    public static readonly IReadOnlyCollection<string> SortableFields = ["organizationName", "state", "requestedAtUtc"];
    public ModuleRequestState? Status { get; init; }
    public string? Key { get; init; }
}

public sealed record ModuleRequestFilterCounts(int Total, IReadOnlyList<ModuleRequestStatusCount> Statuses,
    IReadOnlyList<ModuleRequestKeyCount> Modules);
public sealed record ModuleRequestStatusCount(ModuleRequestState Status, int Count);
public sealed record ModuleRequestKeyCount(string Key, int Count);
/// <summary>Un cliente anterior no envía cómo se consigue el módulo: se conserva lo guardado.</summary>
public sealed record UpdateModuleOfferRequest(bool? Offered, uint? Version, string? Reason, bool? AllowsRequest = null, bool? AllowsTrial = null);
public sealed record ApproveModuleRequest(uint? Version, string? Reason, DateOnly? ExpiresOn);
public sealed record RejectModuleRequest(uint? Version, string? PublicReason);
