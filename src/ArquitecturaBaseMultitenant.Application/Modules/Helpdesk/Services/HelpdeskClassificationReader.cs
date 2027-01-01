using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Services.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Settings;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Vincula el catálogo original con la revisión del pedido, la cuenta de Plataforma y los dos topes de la misma edición.</summary>
internal sealed class HelpdeskClassificationReader(HelpdeskSyncGuard scope, IHelpdeskInboxRepository requests,
    IHelpdeskClassificationSettingsRepository settings, IHelpdeskClassificationOfferReader offers,
    IOpenRouterConnectionRepository connections) : IPlatformClassificationSource, IHelpdeskClassificationOptionsReader
{
    public async Task<HelpdeskClassificationOptionsRow?> ReadAsync(HelpdeskTicketTarget target, Guid authorizationId,
        CancellationToken ct)
    {
        if (authorizationId == Guid.Empty) return null;
        var offer = await CurrentAsync(target, ct);
        return offer?.Selection.Options.AuthorizationId == authorizationId ? offer.Selection : null;
    }

    public async Task<PlatformClassificationOrigin?> ReadAsync(Guid organizationId, Guid requestId, CancellationToken ct)
    {
        var target = new HelpdeskTicketTarget(organizationId, requestId);
        var offer = await CurrentAsync(target, ct);
        if (offer is not null)
            return new((uint)offer.Selection.Revision, offer.Current, offer.Tariff, offer.CanReconcile);

        // Un comprobante tardío puede ajustar el gasto anterior, nunca habilitar un nuevo envío.
        if (!target.IsValid || scope.TenantId != organizationId) return null;
        var original = await offers.FindAsync(target, ct);
        return original is { CanReconcile: true, Selection.Revision: > 0 } && original.Selection.Target == target
            && scope.TenantId == organizationId ? new((uint)original.Selection.Revision, null, null, true) : null;
    }

    public async Task<OpenRouterReceiptReading?> FindReceiptAsync(Guid operationId, Guid attemptId, CancellationToken ct)
    {
        var receipt = (await offers.FindReceiptAsync(operationId, attemptId, ct))?.Reading;
        if (receipt is not { Authorized: true, Final: true }) return null;
        var attempt = receipt.Receipt.Attempt;
        return attempt.OperationId == operationId && attempt.AttemptId == attemptId
            && attempt.Binding.Request.Classification?.OrganizationId == scope.TenantId
            && receipt.Quote.Binding == attempt.Binding ? receipt : null;
    }

    private async Task<HelpdeskClassificationOfferRow?> CurrentAsync(HelpdeskTicketTarget target, CancellationToken ct)
    {
        if (!target.IsValid || scope.TenantId != target.OrganizationId || !await scope.IsEnabledAsync(ct)) return null;
        var offer = await offers.FindAsync(target, ct);
        if (offer is null || !Matches(target, offer)) return null;
        var binding = offer.Tariff.Quote.Binding;
        var grant = binding.Request.Classification!;
        var (version, connection) = await connections.ReadAsync(ct);
        if (version != binding.ConnectionVersion || connection is not { LastTestSucceeded: true }) return null;
        HelpdeskClassificationSettingsRow? limits;
        try
        {
            limits = await settings.ReadAsync(binding.LimitsVersion, ct);
        }
        catch (ConcurrencyConflictException)
        {
            return null;
        }
        if (limits is not { Daily.Amount: > 0, Monthly.Amount: > 0 }
            || !limits.Currency.Equals(limits.Daily.Currency) || !limits.Currency.Equals(limits.Monthly.Currency)
            || !limits.Daily.Equals(grant.DailyClassificationBudget)
            || !limits.Monthly.Equals(grant.MonthlyClassificationBudget)) return null;
        var request = await requests.ReadRequestAsync(target.RequestId, ct);
        if (request is not { DeliveryState: HelpdeskDeliveryState.Uncertain, JiraId: null }
            || request.Status == HelpdeskRequestStatus.Deleted || request.Id != target.RequestId
            || request.TenantId != target.OrganizationId || request.Revision != offer.Selection.Revision
            || request.Type != offer.Selection.Type || scope.TenantId != target.OrganizationId) return null;
        return await scope.IsEnabledAsync(ct) ? offer : null;
    }

    private static bool Matches(HelpdeskTicketTarget target, HelpdeskClassificationOfferRow offer)
    {
        var selection = offer.Selection;
        var quote = offer.Tariff.Quote;
        var binding = quote.Binding;
        return selection.Target == target && selection.Revision > 0 && offer.Tariff.Authorized
            && binding.ConnectionId == PlatformOpenRouterConnection.SingletonId
            && binding.Request.Classification is { } grant && grant.OrganizationId == target.OrganizationId
            && grant.RequestId == target.RequestId && quote.OperationId == target.RequestId
            && grant.AuthorizationId == selection.Options.AuthorizationId && grant.AuthorizationId == offer.Tariff.AttemptId
            && OpenRouterUsagePolicy.Revalidate(binding, offer.Current).IsSuccess;
    }
}
