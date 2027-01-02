using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Api.Contracts.Platform;

/// <summary>Filtros compartidos por los pedidos y sus conteos. No se registra la búsqueda ni los motivos.</summary>
public sealed class ModuleRequestsQuery
{
    public int Page { get; init; } = PagedRequest.DefaultPage;
    public int PageSize { get; init; } = PagedRequest.DefaultPageSize;
    public ModuleRequestState? Status { get; init; }
    public string? Key { get; init; }
    public string? Search { get; init; }
    public string? Sort { get; init; }

    public ListModuleRequestsRequest ToModel() => new()
    {
        Key = Key,
        Status = Status,
        Search = Search,
        Sort = Sort,
        Page = Page,
        PageSize = PageSize,
    };

    public override string ToString() => nameof(ModuleRequestsQuery);
}

/// <summary>Página de la serie de precios de un módulo.</summary>
public sealed class ModulePricesQuery
{
    public int Page { get; init; } = PagedRequest.DefaultPage;
    public int PageSize { get; init; } = PagedRequest.DefaultPageSize;
    public ListModulePricesRequest ToModel() => new() { Page = Page, PageSize = PageSize };
}

public sealed record PublishModulePriceHttpRequest(Money? Amount, DateOnly? StartsOn, IReadOnlyList<ModulePriceLimitInput>? Limits, string? Reason)
{
    public PublishModulePriceRequest ToModel() => new(Amount, StartsOn, Limits, Reason);
    public override string ToString() => nameof(PublishModulePriceHttpRequest);
}

public sealed record SetModuleLimitHttpRequest(ModuleLimitValue? Value, DateOnly? ExpiresOn, uint? Version, string? Reason)
{
    public SetModuleLimitRequest ToModel() => new(Value, ExpiresOn, Version, Reason);
    public override string ToString() => nameof(SetModuleLimitHttpRequest);
}

public sealed record RemoveModuleLimitHttpRequest(uint? Version, string? Reason)
{
    public override string ToString() => nameof(RemoveModuleLimitHttpRequest);
}

public sealed record UpdateModuleOfferHttpRequest(bool? Offered, uint? Version, string? Reason, bool? AllowsRequest = null, bool? AllowsTrial = null)
{
    public UpdateModuleOfferRequest ToModel() => new(Offered, Version, Reason, AllowsRequest, AllowsTrial);
    public override string ToString() => nameof(UpdateModuleOfferHttpRequest);
}

public sealed record ApproveModuleHttpRequest(uint? Version, string? Reason, DateOnly? ExpiresOn)
{
    public ApproveModuleRequest ToModel() => new(Version, Reason, ExpiresOn);
    public override string ToString() => nameof(ApproveModuleHttpRequest);
}

public sealed record RejectModuleHttpRequest(uint? Version, string? PublicReason)
{
    public RejectModuleRequest ToModel() => new(Version, PublicReason);
    public override string ToString() => nameof(RejectModuleHttpRequest);
}
