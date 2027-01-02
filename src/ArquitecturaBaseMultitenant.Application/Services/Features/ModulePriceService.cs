using System.Collections.Immutable;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Services.Platform;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Features;

/// <summary>Publica la revisión y su motivo en el mismo commit, únicamente para un operador habilitado.</summary>
internal sealed class ModulePriceService(IFeatureCatalog catalog, ModulePriceWriter writer, ICurrentUser actor,
    IPlatformPermissionService permissions, ISecurityEventRepository events, IRequestInfo request, IUnitOfWork unitOfWork,
    IRequestValidator validator, PlatformModuleDetailBuilder details, TimeProvider clock, ILogger<ModulePriceService> logger) : IModulePriceService
{
    private static readonly Error Denied = Error.Forbidden("Http.Forbidden", "Platform module management permission required.");

    public Task<Result<PlatformModuleDetailResponse>> GetAsync(string key, ListModulePricesRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<PlatformModuleDetailResponse>(logger, clock, "GetPlatformModule", async () =>
        {
            ArgumentNullException.ThrowIfNull(request);
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            return Find(key) is { } module ? await details.BuildAsync(module, request, ct) : TenantFeatureErrors.NotFound;
        });

    public Task<Result<ModulePricePublishedResponse>> PublishAsync(string key, PublishModulePriceRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<ModulePricePublishedResponse>(logger, clock, "PublishModulePrice", async () =>
        {
            ArgumentNullException.ThrowIfNull(request);
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            var limits = request.Limits!.Select(limit => new ModuleLimitCeiling(limit.Key!, limit.Value!.Count, limit.Value.Amount)).ToImmutableArray();
            var published = await PublishAsync(key, request.Amount!, request.StartsOn!.Value, limits, request.Reason!, ct);
            return published.IsSuccess ? new ModulePricePublishedResponse(published.Value) : published.Error;
        });

    private FeatureDefinition? Find(string key) => catalog.All.SingleOrDefault(m => m.Key == key && m.Supports(TenantKind.Business));

    internal async Task<Result<Guid>> PublishAsync(string key, Money amount, DateOnly startsOn, ImmutableArray<ModuleLimitCeiling> limits,
        string reason, CancellationToken ct)
    {
        if (actor.Access != Access.Platform || actor.UserId is not { } id
            || !await permissions.HasPermissionAsync(id, PlatformPermissions.Modules.Manage, ct)) return Denied;
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > TextLimits.Description) return RequestErrors.InvalidRequest;
        if (Find(key) is not { } module) return TenantFeatureErrors.NotFound;

        return await unitOfWork.ExecuteInTransactionAsync<Result<Guid>>(async token =>
        {
            var result = await writer.PublishAsync(module, amount, startsOn, limits, reason, token);
            if (result.IsFailure) return result.Error;
            var changes = new SecurityEventChanges();
            changes.AddSubject("modules." + key + ".price", result.Value);
            changes.AddCount("includedLimits", null, limits.Length);
            events.Add(SecurityEvent.ForModulePrice(id, reason.Trim(), clock.GetUtcNow().UtcDateTime)
                .WithEvidence(changes, request.IpAddress));
            return result;
        }, CommitPolicy.OnSuccess, ct);
    }
}
