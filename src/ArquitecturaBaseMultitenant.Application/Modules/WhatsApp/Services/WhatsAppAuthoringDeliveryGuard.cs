using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Corre con la cuenta vinculada revalidada. Formularios decide la vigencia y el permiso de cada clase de propuesta.</summary>
internal sealed class WhatsAppAuthoringDeliveryGuard(IFeatureService features, IPermissionService permissions, IUserLookup accounts,
    IStructuredAuthoring authoring)
{
    internal async Task<Result<bool>> CheckAsync(StructuredAuthoringProposal proposal, string waId, CancellationToken ct)
    {
        if (!await features.IsEnabledAsync(WhatsAppFeature.Key, ct) || !await features.IsEnabledAsync("assistant", ct)
            || !await permissions.HasPermissionAsync(proposal.RequestedByUserId, Permissions.Assistant.Use, ct)
            || await accounts.FindMethodAsync(LoginMethodType.Phone, waId, ct) is not { VerifiedAtUtc: { } verified } phone
            || phone.UserId != proposal.RequestedByUserId || verified > proposal.RequestedAtUtc) return false;

        var status = await authoring.InspectAsync([new(proposal.Id, proposal.Kind, proposal.CatalogId)], ct);
        return status is [{ Unavailable: null, CreatedId: null } current] && current.ProposalId == proposal.Id;
    }
}
