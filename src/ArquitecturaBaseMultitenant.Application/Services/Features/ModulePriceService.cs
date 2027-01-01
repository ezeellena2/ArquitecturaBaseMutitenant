using System.Collections.Immutable;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Features;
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
    TimeProvider clock, ILogger<ModulePriceService> logger) : IModulePriceService
{
    private static readonly Error Denied = Error.Forbidden("Http.Forbidden", "Platform module management permission required.");

    public Task<Result<Guid>> PublishAsync(string key, Money amount, DateOnly startsOn, ImmutableArray<ModuleLimitCeiling> limits,
        string reason, CancellationToken ct) =>
        OperationLog.RunAsync<Guid>(logger, clock, "PublishModulePrice", async () =>
        {
            if (actor.Access != Access.Platform || actor.UserId is not { } id
                || !await permissions.HasPermissionAsync(id, PlatformPermissions.Modules.Manage, ct)) return Denied;
            if (string.IsNullOrWhiteSpace(reason) || reason.Length > TextLimits.Description) return RequestErrors.InvalidRequest;
            var module = catalog.All.SingleOrDefault(m => m.Key == key && m.Supports(TenantKind.Business));
            if (module is null) return TenantFeatureErrors.NotFound;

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
        });
}
