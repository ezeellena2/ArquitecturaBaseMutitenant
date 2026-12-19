using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormCatalogDeletionService(IFormCatalogDeletionReader reader, ICurrentUser user,
    IPermissionService permissions, IFeatureService features, TimeProvider clock, ILogger<FormCatalogDeletionService> logger) : IFormCatalogDeletionService
{
    private static readonly Error Forbidden = Error.Forbidden("Http.Forbidden", "Catalog management permission required.");

    public Task<Result<FormCatalogDeletionResponse>> GetAsync(Guid catalogId, CancellationToken ct) =>
        OperationLog.RunAsync<FormCatalogDeletionResponse>(logger, clock, "GetFormCatalogDeletion", async () =>
        {
            if (user is not { Access: Access.Business, UserId: { } actor, IntegrationCredentialId: null }
                || !await permissions.HasPermissionAsync(actor, Permissions.Forms.CatalogsManage, ct))
                return Forbidden;

            var catalog = await reader.FindAsync(catalogId, ct);
            if (!await permissions.HasPermissionAsync(actor, Permissions.Forms.CatalogsManage, ct)) return Forbidden;
            if (catalog is null || !await features.IsEnabledAsync("forms", ct)) return FormCatalogErrors.NotFound;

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
