using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Application.Services.Features;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>Bandeja y filtros del operador sobre el mismo catálogo, con vigencia calculada para el instante de la consulta.</summary>
internal sealed class PlatformModuleRequestService(IPlatformModuleRequestReader reader, IRequestValidator validator,
    IFeatureCatalog catalog, ModuleTexts texts, IPlatformPermissionService permissions, PlatformAuditWriter audit,
    TimeProvider clock, ILogger<PlatformModuleRequestService> logger) : IPlatformModuleRequestService
{
    public Task<Result<PagedResult<PlatformModuleRequestResponse>>> ListRequestsAsync(ListModuleRequestsRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<PagedResult<PlatformModuleRequestResponse>>(logger, clock, "ListPlatformModuleRequests", async () =>
        {
            ArgumentNullException.ThrowIfNull(request);
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            var installed = catalog.All.Where(module => module.Supports(TenantKind.Business)).ToDictionary(module => module.Key);
            var page = await reader.ListAsync(request, [.. installed.Keys], ct);
            var manage = await permissions.HasPermissionAsync(audit.CurrentOperatorId(), PlatformPermissions.Modules.Manage, ct);
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            return page.Map(row =>
            {
                var (on, endsOn) = OrganizationModuleStatePolicy.Effective(installed[row.Key], row.Grants, nowUtc);
                return new PlatformModuleRequestResponse(row.Id, row.TenantId, row.OrganizationName, row.OrganizationSlug ?? string.Empty,
                    row.OrganizationStatus, row.Key, texts.Name(row.Key, CultureInfo.CurrentUICulture), row.Offered, row.State,
                    row.RequestedBy, row.RequestedAtUtc, row.DecidedBy, row.DecidedAtUtc, row.Reason, row.PublicReason,
                    row.ExpiresOn, on, endsOn, row.Previous, row.Version,
                    OrganizationModuleStatePolicy.Decisions(manage, row.State, row.OrganizationStatus, row.Offered));
            });
        });

    public Task<Result<ModuleRequestFilterCounts>> CountRequestsAsync(ListModuleRequestsRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<ModuleRequestFilterCounts>(logger, clock, "CountPlatformModuleRequests", async () =>
        {
            ArgumentNullException.ThrowIfNull(request);
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            var keys = catalog.All.Where(module => module.Supports(TenantKind.Business)).Select(module => module.Key).ToArray();
            return await reader.CountAsync(request, keys, ct);
        });
}
