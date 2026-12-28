using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.OrganizationSettings;

/// <summary>Consulta y pedidos de la organización del acceso activo. En K1 todavía no hay ofertas ni pedidos persistidos.</summary>
internal sealed class OrganizationModuleService(TimeProvider clock,
    ILogger<OrganizationModuleService> logger) : IOrganizationModuleService
{
    public Task<Result<IReadOnlyList<OrganizationModuleResponse>>> ListAsync(string? key, CancellationToken ct) =>
        OperationLog.RunAsync<IReadOnlyList<OrganizationModuleResponse>>(logger, clock, "ListOrganizationModule", () =>
            Task.FromResult<Result<IReadOnlyList<OrganizationModuleResponse>>>(key is null ? Result.Success<IReadOnlyList<OrganizationModuleResponse>>([]) : TenantFeatureErrors.NotFound));

    public Task<Result<ModuleRequestedResponse>> RequestAsync(string key, CancellationToken ct) =>
        OperationLog.RunAsync<ModuleRequestedResponse>(logger, clock, "RequestOrganizationModule", () =>
            Task.FromResult<Result<ModuleRequestedResponse>>(TenantFeatureErrors.NotFound));

    public Task<Result> CancelAsync(Guid id, uint? version, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "CancelOrganizationModule", () =>
            Task.FromResult<Result>(ModuleRequestErrors.NotFound));
}
