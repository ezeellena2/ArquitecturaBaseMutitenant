using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormCatalogDeletionService(IFormCatalogDeletionReader reader, ICurrentUser user, ITenantContext tenant,
    IRequestCacheGenerations generations, IAccessStatusCache status, ITenantStatusCache tenants,
    IPermissionService permissions, IFeatureService features, TimeProvider clock, ILogger<FormCatalogDeletionService> logger) : IFormCatalogDeletionService
{
    private static readonly Error Forbidden = Error.Forbidden("Http.Forbidden", "Catalog management permission required.");

    public Task<Result<FormCatalogDeletionResponse>> GetAsync(Guid catalogId, CancellationToken ct) =>
        OperationLog.RunAsync<FormCatalogDeletionResponse>(logger, clock, "GetFormCatalogDeletion", async () =>
        {
            if (user is not { Access: Access.Business, UserId: { } actor, IntegrationCredentialId: null }
                || tenant is not { TenantKind: TenantKind.Business, TenantId: { } tenantId }
                || !await permissions.HasPermissionAsync(actor, Permissions.Forms.CatalogsManage, ct))
                return Forbidden;

            var catalog = await reader.FindAsync(catalogId, ct);
            // La lectura puede terminar después de una revocación confirmada en otra réplica.
            generations.RefreshOnNextRead();
            if (await status.GetUserStatusAsync(actor, ct) != UserStatus.Active
                || await tenants.GetStatusAsync(tenantId, ct) != TenantStatus.Active
                || await status.GetMemberStatusAsync(actor, tenantId, TenantKind.Business, ct) != MemberStatus.Active)
                return Forbidden;
            if (!await features.IsEnabledAsync("forms", ct)) return FormCatalogErrors.NotFound;
            if (!await permissions.HasPermissionAsync(actor, Permissions.Forms.CatalogsManage, ct)) return Forbidden;
            if (catalog is null) return FormCatalogErrors.NotFound;

            // Hasta tener cobertura histórica desde el alta, incluso una consulta sin referencias bloquea.
            var reason = catalog switch
            {
                { ProposalState: FormCatalogProposalState.Pending } => FormCatalogDeletionReason.PendingProposal,
                { Source: not (FormCatalogSource.Manual or FormCatalogSource.Members or FormCatalogSource.Contacts) }
                    => FormCatalogDeletionReason.ExternalSource,
                { HasKnownUse: true } => FormCatalogDeletionReason.Used,
                _ => FormCatalogDeletionReason.HistoryIncomplete,
            };
            return new FormCatalogDeletionResponse(false, catalog.Version, catalog.OptionCount, reason);
        });
}
