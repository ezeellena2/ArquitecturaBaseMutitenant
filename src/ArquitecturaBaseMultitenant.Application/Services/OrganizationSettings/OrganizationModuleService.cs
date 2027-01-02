using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Application.Services.Features;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.OrganizationSettings;

/// <summary>Consulta y pedidos del acceso activo. La habilitación y la oferta se releen bajo los bloqueos de escritura.</summary>
internal sealed class OrganizationModuleService(OrganizationModuleResolver resolver, IOrganizationModuleStateReader reader,
    IFeatureCatalog catalog, OrganizationModuleWriter writer, OrganizationModuleTrialWriter trials, ITenantContext tenant,
    IRequestValidator validator, IUnitOfWork unitOfWork,
    TimeProvider clock, ILogger<OrganizationModuleService> logger) : IOrganizationModuleService
{
    public Task<Result<IReadOnlyList<OrganizationModuleResponse>>> ListAsync(string? key, CancellationToken ct) =>
        OperationLog.RunAsync<IReadOnlyList<OrganizationModuleResponse>>(logger, clock, "ListOrganizationModule", async () =>
        {
            var list = await resolver.ListAsync(ct);
            if (key is null) return Result.Success(list);
            var item = list.SingleOrDefault(row => row.Key == key);
            return item is null ? TenantFeatureErrors.NotFound : Result.Success<IReadOnlyList<OrganizationModuleResponse>>([item]);
        });

    public Task<Result<ModuleRequestedResponse>> RequestAsync(string key, CancellationToken ct) =>
        OperationLog.RunAsync<ModuleRequestedResponse>(logger, clock, "RequestOrganizationModule", async () =>
        {
            if (!IsInstalled(key)) return TenantFeatureErrors.NotFound;
            try
            {
                return await unitOfWork.ExecuteInTransactionAsync(token => writer.RequestAsync(key, token), CommitPolicy.OnSuccess, ct);
            }
            catch (UniqueConstraintViolationException error) when (error.ConstraintName == UniqueKeys.PendingModuleRequest)
            {
                return ModuleRequestErrors.AlreadyPending;
            }
        });

    public Task<Result<ModuleTrialResponse>> StartTrialAsync(string key, StartModuleTrialRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<ModuleTrialResponse>(logger, clock, "StartOrganizationModuleTrial", async () =>
        {
            ArgumentNullException.ThrowIfNull(request);
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            if (!IsInstalled(key)) return TenantFeatureErrors.NotFound;
            var reviewed = new ModuleTrialOffer(request.Days!.Value, request.TimeZoneId!, request.EndsOn!.Value);
            try
            {
                return await unitOfWork.ExecuteInTransactionAsync(token => trials.StartAsync(tenant.RequiredTenantId, key, reviewed, token),
                    CommitPolicy.OnSuccess, ct);
            }
            catch (UniqueConstraintViolationException error) when (error.ConstraintName == UniqueKeys.ModuleTrial)
            {
                return ModuleTrialErrors.AlreadyUsed;
            }
        });

    public Task<Result> CancelAsync(Guid id, uint? version, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "CancelOrganizationModule", async () =>
        {
            var key = await reader.FindRequestKeyAsync(id, ct);
            if (key is null || !IsInstalled(key)) return ModuleRequestErrors.NotFound;
            if (version is null) return FieldErrors.Validation("version", ValidationTexts.Required);
            return await unitOfWork.ExecuteInTransactionAsync(token => writer.CancelAsync(id, key, version.Value, token),
                CommitPolicy.OnSuccess, ct);
        });

    private bool IsInstalled(string key) =>
        catalog.All.Any(module => module.Key == key && module.Supports(TenantKind.Business));
}
