using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>Catálogo y bandeja de pedidos de Plataforma. En K1 todavía no hay ofertas ni pedidos persistidos.</summary>
internal sealed class PlatformModuleService(IRequestValidator validator, TimeProvider clock,
    ILogger<PlatformModuleService> logger) : IPlatformModuleService
{
    public Task<Result<IReadOnlyList<PlatformModuleResponse>>> ListAsync(CancellationToken ct) =>
        OperationLog.RunAsync<IReadOnlyList<PlatformModuleResponse>>(logger, clock, "ListPlatformModule", () =>
            Task.FromResult<Result<IReadOnlyList<PlatformModuleResponse>>>(Result.Success<IReadOnlyList<PlatformModuleResponse>>([])));

    public Task<Result<VersionResponse>> UpdateAsync(string key, UpdateModuleOfferRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<VersionResponse>(logger, clock, "UpdatePlatformModule", () =>
            Task.FromResult<Result<VersionResponse>>(TenantFeatureErrors.NotFound));

    public Task<Result<PagedResult<PlatformModuleRequestResponse>>> ListRequestsAsync(ListModuleRequestsRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<PagedResult<PlatformModuleRequestResponse>>(logger, clock, "ListRequestsPlatformModule", async () =>
        {
            ArgumentNullException.ThrowIfNull(request);
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            return new PagedResult<PlatformModuleRequestResponse>([], request.Page, request.PageSize, 0);
        });

    public Task<Result<ModuleRequestFilterCounts>> CountRequestsAsync(ListModuleRequestsRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<ModuleRequestFilterCounts>(logger, clock, "CountRequestsPlatformModule", async () =>
        {
            ArgumentNullException.ThrowIfNull(request);
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            return new ModuleRequestFilterCounts(0, [], []);
        });

    public Task<Result<VersionResponse>> ApproveAsync(Guid id, ApproveModuleRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<VersionResponse>(logger, clock, "ApprovePlatformModule", () =>
            Task.FromResult<Result<VersionResponse>>(ModuleRequestErrors.NotFound));

    public Task<Result<VersionResponse>> RejectAsync(Guid id, RejectModuleRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<VersionResponse>(logger, clock, "RejectPlatformModule", () =>
            Task.FromResult<Result<VersionResponse>>(ModuleRequestErrors.NotFound));
}
