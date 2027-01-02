using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Models.Platform;

/// <summary>
/// La ficha de un módulo para Plataforma: su oferta, el precio que rige y el que viene, lo que hace falta para publicar otro y la serie
/// por páginas.
/// </summary>
public sealed record PlatformModuleDetailResponse(string Key, string Name, string Description, ModulePriceResponse? CurrentPrice,
    ModulePriceResponse? NextPrice, string Currency, DateOnly EarliestStartsOn, string TimeZoneId, int NoticeDays,
    IReadOnlyList<ModuleLimitRangeResponse> Limits, PagedResult<ModulePriceHistoryResponse> Prices);

/// <summary>Entre qué valores puede fijarse un tope. Un presupuesto no tiene mínimo.</summary>
public sealed record ModuleLimitRangeResponse(string Key, string Name, string Unit, int? Minimum, ModuleLimitValue Maximum);

public sealed record ModulePriceHistoryResponse(ModulePriceResponse Price, string Reason, DateTime PublishedAtUtc, ModuleRequestActor? PublishedBy);

public sealed record ListModulePricesRequest : PagedRequest;

public sealed record PublishModulePriceRequest(Money? Amount, DateOnly? StartsOn, IReadOnlyList<ModulePriceLimitInput>? Limits, string? Reason);
public sealed record ModulePriceLimitInput(string? Key, ModuleLimitValue? Value);
public sealed record ModulePricePublishedResponse(Guid Id);
