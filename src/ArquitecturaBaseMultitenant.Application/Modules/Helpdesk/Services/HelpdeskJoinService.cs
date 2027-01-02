using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Guarda la participación y su único comentario bajo el mismo bloqueo del pedido.</summary>
internal sealed class HelpdeskJoinService(HelpdeskAccessGuard access, IHelpdeskSyncRepository requests,
    IHelpdeskRequestReader reader, IHelpdeskMessageRepository messages, IHelpdeskTurnWriter turns,
    IDurableIdempotencyWriter binding, IRequestValidator validator, IUnitOfWork unitOfWork,
    TimeProvider clock, ILogger<HelpdeskJoinService> logger, IOptions<HelpdeskOptions> options,
    HelpdeskChannelWriter channel) : IHelpdeskJoinService
{
    public Task<Result<HelpdeskMessageResponse>> JoinAsync(Guid id, HelpdeskJoinRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<HelpdeskMessageResponse>(logger, clock, "HelpdeskJoin", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } error) return error;
            var actor = await access.CheckRequesterAsync(ct);
            if (actor.IsFailure) return actor.Error;
            var initial = actor.Value;
            var result = await unitOfWork.ExecuteInTransactionAsync<Result<HelpdeskMessageResponse>>(async token =>
            {
                var row = await requests.LockAsync(id, token);
                if (row is null || row.TenantId != initial.TenantId || row.Visibility != HelpdeskVisibility.Shared)
                    return HelpdeskRequestErrors.NotFound;

                var state = await reader.ConversationAsync(id, initial, token);
                var authorized = await access.CheckRequesterAsync(token);
                if (authorized.IsFailure) return authorized.Error;
                var member = authorized.Value;
                if (!initial.SamePeriod(member) || state is null || state.Scope != row.GetScope())
                    return HelpdeskRequestErrors.NotFound;
                if (row.Version != request.Version || state.Version != row.Version
                    || !state.CanJoin(member, options.Value.JoinWritesEnabled))
                    return RequestErrors.ConcurrencyConflict;

                var prefix = HelpdeskTexts.Get("Helpdesk.Joined", CultureInfo.CurrentUICulture);
                var joined = HelpdeskMessage.Joined(row, member.UserId, member.PeriodId, prefix, request.Text,
                    clock.GetUtcNow().UtcDateTime);
                if (joined.IsFailure) return joined.Error;
                messages.AddParticipant(HelpdeskParticipant.ForFollower(row, member.UserId, member.PeriodId));
                messages.Add(joined.Value);
                binding.Bind(HelpdeskMessageIdempotencyContributor.ReferenceKind, joined.Value.Id);
                channel.Record(row);
                await turns.SendAsync(token);
                return HelpdeskMessageIdempotencyContributor.Response(joined.Value);
            }, CommitPolicy.OnSuccess, ct);
            if (result.IsFailure) return result.Error;

            var latest = await reader.FindScopeAsync(id, ct, initial);
            var recipient = await access.CheckRequesterAsync(ct);
            if (recipient.IsFailure || !initial.SamePeriod(recipient.Value) || latest is not { Participates: true }
                || !recipient.Value.Policy.CanRead(latest.Scope, latest.Participates)) return HelpdeskRequestErrors.NotFound;
            return result;
        });
}
