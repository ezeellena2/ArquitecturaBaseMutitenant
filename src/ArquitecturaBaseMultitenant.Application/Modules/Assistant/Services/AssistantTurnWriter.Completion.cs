using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed partial class AssistantTurnWriter
{
    internal async Task<Result> CompleteAsync(Guid id, Guid lease, string status, string? code, CancellationToken ct)
    {
        // Final accounting does not depend on live permission/feature/notice. It uses the admitted binding.
        var hint = await turns.GetAsync(Owner, Access, id, false, ct);
        var mayWriteContent = false;
        if (hint is not null)
        {
            var original = await durable.GetByIdAsync(Owner, Access, hint.BindingId, ct);
            var fenced = await privacy.LockAsync(Owner, original?.SubjectUserIds ?? [], ct);
            mayWriteContent = fenced.IsSuccess;
            await durable.LockAsync(Owner, Access, Guid.Empty, hint.ConversationId, ct);
        }
        var work = await turns.GetWorkAsync(id, true, ct);
        if (work is null || work.OwnerUserId != Owner || work.Access != Access || work.ScopeTenantId != identity.TenantId) return AssistantErrors.TurnNotFound;
        if (work.IsTerminal) return Result.Success();
        if (work.LeaseId != lease) return AssistantErrors.TurnInProgress;
        if (work.StopRequested) status = "Stopped";
        // Al vencer el plazo, lo que el worker supo del proveedor se conserva (0064 §7): un paso cortado en vuelo es incierto, no
        // «no disponible», y una respuesta del proveedor dice su motivo. Lo demás queda como no disponible.
        else if (work.DeadlineAtUtc <= clock.GetUtcNow().UtcDateTime)
        {
            status = "Failed";
            code = code is not null && AssistantErrors.ProviderFailureCodes.Contains(code) ? code : AssistantErrors.ProviderUnavailable.Code;
        }
        // 0064 §7: lo que arregla el operador no se le dice a quien paga con la clave de la plataforma.
        code = AssistantProviderIssuePolicy.Shown(code, work.Funding, work.Access);
        var completed = await usage.CompleteAsync(Binding, id, ct);
        if (completed.IsFailure) return completed;
        work.Finish(status);
        signals.StageNotice(work.OwnerUserId, id);
        // Deletion can race a provider callback; no deleted content is reconstructed.
        if (!mayWriteContent) return Result.Success();
        var safe = await privacy.CheckAsync(Owner, [], ct);
        if (safe.IsFailure) return Result.Success();
        var turn = await turns.GetAsync(Owner, Access, id, true, ct);
        if (turn is null) return Result.Success();
        var allowed = await policy.AuthorizeAsync(ct);
        if (allowed.IsFailure)
        {
            // Only technical terminal metadata changes after revocation; do not read partial chat for a new snapshot.
            turn.Finish("Failed"); work.Finish("Failed");
            await turns.FinishMessageStatusAsync(Owner, Access, turn, "Failed", ct);
            await turns.SetSnapshotAsync(Owner, Access, turn.BindingId, null, ct);
            return Result.Success();
        }
        var binding = await durable.GetByIdAsync(Owner, Access, turn.BindingId, ct);
        if (binding?.SnapshotJson is null) return Result.Success();
        var safeSubjects = await privacy.CheckAsync(Owner, binding.SubjectUserIds, ct);
        if (safeSubjects.IsFailure)
        {
            turn.Finish("Failed"); work.Finish("Failed");
            await turns.FinishMessageStatusAsync(Owner, Access, turn, "Failed", ct);
            await turns.SetSnapshotAsync(Owner, Access, turn.BindingId, null, ct);
            return Result.Success();
        }
        await turns.CheckpointMessageAsync(Owner, Access, turn, null, status, ct);
        turn.Finish(status);
        var messages = await turns.ListMessagesAsync(Owner, Access, turn.ConversationId, ct, [turn.AssistantMessageId],
            System.Globalization.CultureInfo.GetCultureInfo(work.Culture));
        var message = messages.Single(row => row.Id == turn.AssistantMessageId) with { Status = Enum.Parse<AssistantMessageStatus>(status), Version = 0 };
        var operation = await finance.GetOperationAsync(Binding, id, ct) ?? throw new InvalidOperationException("The admitted operation is missing.");
        var calls = await finance.ListCallsAsync(id, ct);
        var cost = new Money(calls.Sum(row => row.Cost.Amount), operation.ReservedCost.Currency).Round(12);
        var (consumed, reserved) = await ReadDailyQuotaAsync(operation, ct);
        var remaining = Math.Max(0, operation.DailyLimit - consumed - reserved);
        Money? monthlyUsed = Access != Access.Consumer && operation.BudgetMonthId is { } monthId
            ? new Money(await finance.GetCommittedCostAsync(monthId, operation.Funding, ct), cost.Currency).Round(12) : null;
        var result = new AssistantTurnResultResponse(id, message, 0, new AssistantTurnUsageResponse(
            checked((int)calls.Sum(row => row.InputTokens)), checked((int)calls.Sum(row => row.OutputTokens)),
            checked((int)calls.Sum(row => row.CacheWrite5MinutesTokens + row.CacheWrite1HourTokens + row.CacheWriteUnknownTokens)),
            checked((int)calls.Sum(row => row.CacheReadTokens)), cost, remaining <= AssistantTechnicalLimits.RemainingMessagesNotice ? remaining : null, monthlyUsed));
        var conversation = await turns.GetConversationAsync(Owner, Access, turn.ConversationId, null, ct);
        if (conversation is null) return Result.Success();
        turns.TouchActivity(conversation, clock.GetUtcNow().UtcDateTime);
        // Completar sólo escribe la actividad técnica. La versión editable se
        // conserva en el snapshot; xmin del binding pertenece a otra fila.
        result = result with { ConversationVersion = conversation.Version };
        await turns.SetSnapshotAsync(Owner, Access, turn.BindingId, AssistantTurnJson.Serialize(new AssistantTurnSnapshot(result, status == "Failed" ? code ?? AssistantErrors.ProviderUnavailable.Code : null)), ct);
        return Result.Success();
    }
    internal async Task<Result> RecoverAsync(Guid id, Guid lease, CancellationToken ct)
    {
        var work = await turns.GetWorkAsync(id, true, ct);
        if (work is null || work.ScopeTenantId != identity.TenantId) return AssistantErrors.TurnNotFound;
        if (work.IsTerminal) return Result.Success();
        if (work.LeaseId != lease && work.LeaseExpiresAtUtc > clock.GetUtcNow().UtcDateTime) return AssistantErrors.TurnInProgress;
        var binding = new AssistantFinancialBinding(work.OwnerUserId, work.Access, work.ScopeTenantId);
        var completed = await usage.CompleteAsync(binding, id, ct);
        if (completed.IsFailure) return completed;
        work.Finish("Failed");
        signals.StageNotice(work.OwnerUserId, id);
        var turn = await turns.GetAsync(work.OwnerUserId, work.Access, id, true, ct);
        if (turn is not null)
        {
            turn.Finish("Failed");
            await turns.FinishMessageStatusAsync(work.OwnerUserId, work.Access, turn, "Failed", ct);
            await turns.SetSnapshotAsync(work.OwnerUserId, work.Access, turn.BindingId, null, ct);
        }
        return Result.Success();
    }

    private async Task<(int Consumed, int Reserved)> ReadDailyQuotaAsync(AssistantFinancialOperation operation, CancellationToken ct)
    {
        if (operation.Funding == AssistantKeyFunding.PlatformKey)
        {
            var quota = await finance.GetPlatformQuotaAsync(Owner, AssistantQuotaDayResolver.OrganizationOf(operation.Access, operation.ScopeTenantId), operation.DayUtc, ct)
                ?? throw new InvalidOperationException("The admitted daily quota is missing.");
            return (quota.ConsumedQueries, quota.ReservedQueries);
        }

        var own = await finance.GetOwnQuotaAsync(Owner, operation.DayUtc, ct)
            ?? throw new InvalidOperationException("The admitted daily quota is missing.");
        return (own.ConsumedQueries, own.ReservedQueries);
    }
}
