using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Features;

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

public sealed record UpdateModuleOfferHttpRequest(bool? Offered, uint? Version, string? Reason)
{
    public UpdateModuleOfferRequest ToModel() => new(Offered, Version, Reason);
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
