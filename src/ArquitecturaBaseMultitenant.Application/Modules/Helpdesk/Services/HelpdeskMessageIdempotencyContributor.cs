using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>El mismo recibo solo se recupera desde la misma cuenta y período, con el pedido todavía visible.</summary>
internal sealed class HelpdeskMessageIdempotencyContributor(HelpdeskAccessGuard access,
    IHelpdeskMessageRepository messages, IHelpdeskRequestReader requests) : IDurableIdempotencyContributor
{
    internal const string ReferenceKind = HelpdeskMessageReceipts.Kind;
    public string Kind => ReferenceKind;

    public async Task<Result<IdempotentReplayResponse>> ReplayAsync(Guid targetId, CancellationToken ct)
    {
        var initial = await access.CheckMemberAsync(ct);
        if (initial.IsFailure) return initial.Error;
        var message = await messages.FindOwnAsync(targetId, initial.Value.UserId, initial.Value.PeriodId, ct);
        if (message is null || await requests.FindScopeAsync(message.RequestId, ct, initial.Value) is not { } row)
            return HelpdeskRequestErrors.NotFound;
        var current = await access.CheckMemberAsync(ct);
        if (current.IsFailure || !current.Value.SamePeriod(initial.Value) || !current.Value.Policy.CanRead(row.Scope, row.Participates))
            return HelpdeskRequestErrors.NotFound;
        return message.Resolution.HasValue ? IdempotentReplayResponse.Empty(ReferenceKind, targetId, 202)
            : IdempotentReplayResponse.Json(ReferenceKind, targetId, 202, Response(message));
    }

    internal static HelpdeskMessageResponse Response(HelpdeskMessage message) =>
        new(message.Id, null, false, message.Text!, message.CreatedAtUtc, null, HelpdeskDeliveryState.Pending);
}
