using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Services.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Solo la preparación puede consultar Jira. La reserva y la conciliación releen datos locales.</summary>
internal sealed class HelpdeskClassificationOfferReader(HelpdeskSyncGuard scope, IPlatformClassificationOfferReader finance,
    IHelpdeskJiraOptionsClient jira, IHelpdeskJiraSelectionReader selections, OpenRouterClassificationRoute route,
    HelpdeskClassificationOfferCreator creator, TimeProvider clock) : IHelpdeskClassificationOfferReader
{
    private HelpdeskJiraSelection? selection;
    private PlatformClassificationOfferRow? original;
    private bool requested;

    internal async Task<bool> PrepareAsync(HelpdeskTicketTarget target, int revision, HelpdeskRequestType type, CancellationToken ct)
    {
        if (requested) return selection is { } row && row.Target == target && row.Revision == revision && row.Type == type;
        requested = true;
        if (!target.IsValid || scope.TenantId != target.OrganizationId || !await scope.IsEnabledAsync(ct)) return false;
        var current = await finance.FindAsync(target.OrganizationId, target.RequestId, ct);
        if (current is null && await creator.CreateAsync(target, revision, ct))
            current = await finance.FindAsync(target.OrganizationId, target.RequestId, ct);
        if (current is null || current.Revision != revision || !Valid(current, target)) return false;

        var tariff = current.Tariff;
        var expires = tariff.UntilUtc < tariff.Quote.ExpiresAtUtc ? tariff.UntilUtc : tariff.Quote.ExpiresAtUtc;
        var options = await jira.ReadOptionsAsync(target, revision, type, tariff.AttemptId, expires, ct);
        if (options is null || options.ExpiresAtUtc != expires || scope.TenantId != target.OrganizationId
            || !await selections.IsCurrentAsync(options, target, revision, type, tariff.AttemptId, ct)) return false;
        original = current;
        selection = options;
        return true;
    }

    public async Task<HelpdeskClassificationOfferRow?> FindAsync(HelpdeskTicketTarget target, CancellationToken ct)
    {
        if (!target.IsValid || target.OrganizationId != scope.TenantId) return null;
        var current = await finance.FindAsync(target.OrganizationId, target.RequestId, ct);
        if (current is null || target.OrganizationId != scope.TenantId) return null;
        if (selection is { } row && original == current && Valid(current, target)
            && await selections.IsCurrentAsync(row, target, current.Revision, row.Type, current.Tariff.AttemptId, ct))
            return new(row.Selection, current.Scope, current.Tariff, current.CanReconcile);

        // El asiento puede estar pendiente después de reiniciar, cerrar el pedido o retirar el permiso.
        // No se reconstruyen las opciones, ni se acredita la autorización para enviar.
        return current.CanReconcile
            ? new(new(target, current.Revision, default, new(Guid.Empty, [], [])), current.Scope,
                current.Tariff with { Authorized = false }, true)
            : null;
    }

    public async Task<HelpdeskClassificationReceiptRow?> FindReceiptAsync(Guid operationId, Guid attemptId, CancellationToken ct)
    {
        if (scope.TenantId is not { } organizationId) return null;
        var reading = (await finance.FindReceiptAsync(operationId, attemptId, ct))?.Reading;
        return reading?.Quote.Binding.Request.Classification?.OrganizationId == organizationId
            && scope.TenantId == organizationId ? new(reading) : null;
    }

    private bool Valid(PlatformClassificationOfferRow current, HelpdeskTicketTarget target)
    {
        var tariff = current.Tariff;
        var quote = tariff.Quote;
        var now = clock.GetUtcNow().UtcDateTime;
        return tariff.Authorized && tariff.ClassificationRoute == route && tariff.FromUtc <= now && now < tariff.UntilUtc
            && now < quote.ExpiresAtUtc && quote.OperationId == target.RequestId && quote.Binding.Request.Model == route.Model
            && quote.Binding.Request.Classification is { } grant && grant.OrganizationId == target.OrganizationId
            && grant.RequestId == target.RequestId && grant.AuthorizationId == tariff.AttemptId
            && OpenRouterUsagePolicy.Revalidate(quote.Binding, current.Scope).IsSuccess;
    }
}
