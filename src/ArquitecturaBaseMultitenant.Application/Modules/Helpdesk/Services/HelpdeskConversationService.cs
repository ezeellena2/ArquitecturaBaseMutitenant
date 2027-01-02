using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Vuelve a autorizar bajo bloqueo. El mensaje, su comprobante y el turno se confirman juntos.</summary>
internal sealed class HelpdeskConversationService(HelpdeskAccessGuard access, IHelpdeskSyncRepository requests,
    IHelpdeskRequestReader reader, IHelpdeskMessageRepository messages, IHelpdeskSettingsReader settings,
    IHelpdeskTurnWriter turns, IDurableIdempotencyWriter binding, IRequestValidator validator, IUnitOfWork unitOfWork,
    TimeProvider clock, ILogger<HelpdeskConversationService> logger, HelpdeskChannelWriter channel) : IHelpdeskConversationService
{
    public Task<Result<HelpdeskMessageResponse>> ReplyAsync(Guid id, HelpdeskReplyRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<HelpdeskMessageResponse>(logger, clock, "HelpdeskReply", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } error) return error;
            return await SaveAsync(id, request.Text!, null, ct);
        });

    public Task<Result<Guid>> ConfirmAsync(Guid id, HelpdeskConfirmationRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<Guid>(logger, clock, "HelpdeskConfirm", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } error) return error;
            var culture = CultureInfo.CurrentUICulture;
            var text = request.Fixed == true ? HelpdeskTexts.Get("Helpdesk.Fixed", culture)
                : DisplayFormatter.FormatResource(HelpdeskTexts.Get("Helpdesk.StillHappening", culture), culture, request.Text!);
            var result = await SaveAsync(id, text, request, ct);
            return result.IsFailure ? result.Error : result.Value.Id;
        });

    private async Task<Result<HelpdeskMessageResponse>> SaveAsync(Guid id, string text,
        HelpdeskConfirmationRequest? confirmation, CancellationToken ct)
    {
        var initial = await access.CheckMemberAsync(ct);
        if (initial.IsFailure) return initial.Error;
        var result = await unitOfWork.ExecuteInTransactionAsync<Result<HelpdeskMessageResponse>>(async token =>
        {
            var row = await requests.LockAsync(id, token);
            var actor = await access.CheckMemberAsync(token);
            if (actor.IsFailure) return actor.Error;
            var member = actor.Value;
            if (!member.SamePeriod(initial.Value) || row is null)
                return HelpdeskRequestErrors.NotFound;
            var state = await reader.ConversationAsync(id, member, token);
            if (state is null || state.Scope != row.GetScope() || !member.Policy.CanRead(state.Scope, state.Participates))
                return HelpdeskRequestErrors.NotFound;
            if (confirmation is not null && !member.Policy.IsOwn(state.Scope)) return HelpdeskAccessGuard.Forbidden;
            if (row.Status == HelpdeskRequestStatus.Deleted || row.DeliveryState == HelpdeskDeliveryState.Stopped)
                return RequestErrors.ConcurrencyConflict;
            if (!state.CanReply(member, await access.AuthorActiveAsync(state.Scope, member, token))) return HelpdeskAccessGuard.Forbidden;

            var now = clock.GetUtcNow().UtcDateTime;
            var created = confirmation is null
                ? HelpdeskMessage.Reply(row, member.UserId, member.PeriodId, text, now)
                : HelpdeskMessage.Confirmation(row, member.UserId, member.PeriodId, confirmation.Resolution,
                    confirmation.Fixed == true, text, now,
                    (await settings.FindAsync(token))?.ConfirmationDays ?? HelpdeskSettingsLimits.DefaultConfirmationDays);
            if (created.IsFailure) return created.Error;
            var message = created.Value;
            messages.Add(message);
            binding.Bind(HelpdeskMessageIdempotencyContributor.ReferenceKind, message.Id);
            channel.Record(row);
            await turns.SendAsync(token);
            return HelpdeskMessageIdempotencyContributor.Response(message);
        }, CommitPolicy.OnSuccess, ct);
        if (result.IsFailure) return result.Error;
        var recipient = await access.CheckMemberAsync(ct);
        if (recipient.IsFailure || !initial.Value.SamePeriod(recipient.Value)
            || await reader.FindScopeAsync(id, ct, recipient.Value) is not { } saved
            || !recipient.Value.Policy.CanRead(saved.Scope, saved.Participates))
            return HelpdeskRequestErrors.NotFound;
        return result;
    }

    public Task<Result> RefreshAsync(Guid id, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "HelpdeskRefresh", async () =>
        {
            var initial = await access.CheckMemberAsync(ct);
            if (initial.IsFailure) return initial.Error;
            return await unitOfWork.ExecuteInTransactionAsync<Result>(async token =>
            {
                var row = await requests.LockAsync(id, token);
                var current = await access.CheckMemberAsync(token);
                if (current.IsFailure) return current.Error;
                if (!current.Value.SamePeriod(initial.Value) || row is null
                    || await reader.FindScopeAsync(id, token, current.Value) is not { } saved
                    || saved.Scope != row.GetScope() || !current.Value.Policy.CanRead(saved.Scope, saved.Participates))
                    return HelpdeskRequestErrors.NotFound;
                if (row.JiraId is null || row.Status == HelpdeskRequestStatus.Deleted) return RequestErrors.ConcurrencyConflict;
                if (row.RequestRefresh(clock.GetUtcNow().UtcDateTime)) await turns.SendAsync(token);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct);
        });
}
