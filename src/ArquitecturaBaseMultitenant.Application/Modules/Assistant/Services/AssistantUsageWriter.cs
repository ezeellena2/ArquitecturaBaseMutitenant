using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Cierra contabilidad del binding ya admitido, aunque se haya revocado el acceso a datos. Sin chats/proveedor/UOW propia.</summary>
internal sealed class AssistantUsageWriter(IAssistantFinanceRepository repository, TimeProvider clock, AssistantBudgetNotifier? budget = null) : IAssistantUsageFinalizer
{
    internal async Task<AssistantPriceSnapshot?> ReadTitlePriceAsync(AssistantFinancialBinding binding, Guid id, CancellationToken ct) =>
        (await repository.GetOperationAsync(binding, id, ct))?.TitlePrice;

    internal async Task<bool> IsAuthoringCheckpointAsync(AssistantFinancialBinding binding, Guid id, int sequence, CancellationToken ct) =>
        (await repository.GetOperationAsync(binding, id, ct))?.AuthoringAfterSequence == sequence;

    internal async Task<AssistantTurnUsageResponse> ReadTurnUsageAsync(AssistantFinancialBinding binding, Guid id, CancellationToken ct)
    {
        var owner = binding.UserId ?? throw new InvalidOperationException("The admitted turn owner is missing.");
        var operation = await repository.GetOperationAsync(binding, id, ct) ?? throw new InvalidOperationException("The admitted operation is missing.");
        var calls = await repository.ListCallsAsync(id, ct);
        var cost = new Money(calls.Sum(row => row.Cost.Amount), operation.ReservedCost.Currency).Round(12);
        var (consumed, reserved) = await ReadDailyQuotaAsync(owner, operation, ct);
        var remaining = Math.Max(0, operation.DailyLimit - consumed - reserved);
        Money? monthlyUsed = binding.Access != Access.Consumer && operation.BudgetMonthId is { } monthId
            ? new Money(await repository.GetCommittedCostAsync(monthId, operation.Funding, ct), cost.Currency).Round(12) : null;
        return new AssistantTurnUsageResponse(
            checked((int)calls.Sum(row => row.InputTokens)), checked((int)calls.Sum(row => row.OutputTokens)),
            checked((int)calls.Sum(row => row.CacheWrite5MinutesTokens + row.CacheWrite1HourTokens + row.CacheWriteUnknownTokens)),
            checked((int)calls.Sum(row => row.CacheReadTokens)), cost, remaining <= AssistantTechnicalLimits.RemainingMessagesNotice ? remaining : null, monthlyUsed);
    }

    private async Task<(int Consumed, int Reserved)> ReadDailyQuotaAsync(Guid owner, AssistantFinancialOperation operation, CancellationToken ct)
    {
        var organizationId = AssistantQuotaDayResolver.OrganizationOf(operation.Access, operation.ScopeTenantId);
        int consumed, reserved;
        DateTime? expiresAtUtc;
        if (operation.Funding == AssistantKeyFunding.PlatformKey)
        {
            var quota = await repository.GetPlatformQuotaAsync(owner, organizationId, operation.DayUtc, ct)
                ?? throw new InvalidOperationException("The admitted daily quota is missing.");
            (consumed, reserved, expiresAtUtc) = (quota.ConsumedQueries, quota.ReservedQueries, quota.ExpiresAtUtc);
        }
        else
        {
            var own = await repository.GetOwnQuotaAsync(owner, operation.DayUtc, ct)
                ?? throw new InvalidOperationException("The admitted daily quota is missing.");
            (consumed, reserved, expiresAtUtc) = (own.ConsumedQueries, own.ReservedQueries, own.ExpiresAtUtc);
        }

        // Un turno que cruzó la medianoche informa su propio día: lo que ya se usó del siguiente no es de otra zona.
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (expiresAtUtc is null || expiresAtUtc <= nowUtc) return (consumed, reserved);
        var others = (await repository.ListOtherQuotaDaysAsync(owner, organizationId, operation.Funding, operation.DayUtc, nowUtc, ct))
            .Where(row => row.ExpiresAtUtc > nowUtc).ToArray();
        return (consumed + others.Sum(row => row.ConsumedQueries), reserved + others.Sum(row => row.ReservedQueries));
    }

    /// <summary>Completa la reserva mensual de un turno ordinario ya invocado, dentro de la UOW que sella el pase de motor.</summary>
    internal async Task<Result> ReserveAuthoringRemainderAsync(AssistantFinancialBinding binding, Guid id, int sequence,
        AssistantPriceSnapshot price, Money? liveBudget, CancellationToken ct)
    {
        if (binding.Access != Access.Business || binding.UserId is null || sequence is < 1 or >= AssistantTechnicalLimits.MaxCallsPerTurn)
            return AssistantErrors.TurnInProgress;
        await repository.LockAsync(binding, id, ct);
        if (await repository.GetOperationAsync(binding, id, ct) is not
            { State: AssistantFinancialState.Invoked, AuthoringAfterSequence: null, BudgetMonthId: { } monthId, MonthlyBudget: { } budget } operation)
            return AssistantErrors.TurnInProgress;
        if (liveBudget is null || !AssistantContractPolicy.IsValidBudget(liveBudget) || !liveBudget.Currency.Equals(budget.Currency)
            || !price.Input.Currency.Equals(operation.ReservedCost.Currency)) return AssistantErrors.SettingsNotConfigured;
        var calls = await repository.ListCallsAsync(id, ct);
        if (calls.Count != sequence || calls[^1].Sequence != sequence || calls.Any(call => call.IsTitle)) return AssistantErrors.TurnInProgress;
        if (await repository.GetMonthAsync(monthId, ct) is not { } month) return AssistantErrors.SettingsNotConfigured;

        var reserve = AssistantCostPolicy.ReserveAuthoringRemainder(operation, calls, price);
        var used = await repository.GetCommittedAndReservedAmountAsync(monthId, operation.Funding, ct);
        var effectiveBudget = new Money(Math.Min(liveBudget.Amount, budget.Amount), budget.Currency);
        var otherOperations = Math.Max(0m, used - operation.ReservedCost.Amount);
        if (AssistantCostPolicy.MonthlyRefusal(binding.Access, otherOperations, reserve, effectiveBudget, clock.GetUtcNow().UtcDateTime, month.EndUtc) is { } refused)
            return refused;
        return operation.TrySealAuthoringPrice(sequence, AssistantPriceSnapshotBuilder.Copy(price), reserve)
            ? Result.Success() : AssistantErrors.TurnInProgress;
    }

    public async Task<Result<AssistantCallAdmission>> BeginCallAsync(AssistantFinancialBinding binding, Guid operationId,
        int sequence, bool title, CancellationToken ct, bool authoring = false)
    {
        await repository.LockAsync(binding, operationId, ct);
        var operation = await repository.GetOperationAsync(binding, operationId, ct);
        if (operation is null) return AssistantErrors.TurnNotFound;
        var calls = await repository.ListCallsAsync(operationId, ct);
        if (calls.SingleOrDefault(call => call.Sequence == sequence) is { } replay)
        {
            if (replay.IsTitle != title) throw new InvalidOperationException("A call sequence cannot change kind.");
            return new AssistantCallAdmission(replay, false);
        }
        if (operation.State is AssistantFinancialState.Completed or AssistantFinancialState.Released
            || sequence != calls.Count + 1 || sequence > AssistantTechnicalLimits.MaxCallsPerTurn
            || calls.Any(call => call.IsTitle) || title && operation.TitlePrice is null)
            return AssistantErrors.TurnInProgress;
        if (operation.State == AssistantFinancialState.Reserved)
        {
            if (operation.UserId is { } userId)
            {
                if (operation.Funding == AssistantKeyFunding.PlatformKey)
                    (await repository.GetPlatformQuotaAsync(userId,
                        AssistantQuotaDayResolver.OrganizationOf(operation.Access, operation.ScopeTenantId), operation.DayUtc, ct)
                        ?? throw new InvalidOperationException("The reservation lost its quota.")).Consume();
                else
                    (await repository.GetOwnQuotaAsync(userId, operation.DayUtc, ct)
                        ?? throw new InvalidOperationException("The reservation lost its quota.")).Consume();
            }
            operation.MarkInvoked();
        }
        var price = AssistantPriceSnapshotBuilder.Copy(operation.PriceForCall(sequence, title));
        authoring |= !title && operation.UsesAuthoringPriceFor(sequence);
        var call = AssistantFinancialCall.Create(operationId, sequence, title, price, AssistantTechnicalLimits.MaxInputTokens,
            AssistantCostPolicy.OutputTokens(title, authoring), AssistantCostPolicy.ReserveCall(price, title, authoring));
        repository.Add(call);
        return new AssistantCallAdmission(call, true);
    }
    public async Task<Result> RecordUsageAsync(AssistantFinancialBinding binding, Guid operationId, int sequence,
        AssistantCallUsage usage, CancellationToken ct, bool authoring = false)
    {
        await repository.LockAsync(binding, operationId, ct);
        var operation = await repository.GetOperationAsync(binding, operationId, ct);
        if (operation is null) return AssistantErrors.TurnNotFound;
        if (operation.State != AssistantFinancialState.Invoked) return Result.Success();
        var call = (await repository.ListCallsAsync(operationId, ct)).SingleOrDefault(row => row.Sequence == sequence);
        if (call is null) return AssistantErrors.TurnNotFound;
        authoring |= !call.IsTitle && operation.UsesAuthoringPriceFor(sequence);
        var calculated = AssistantCostPolicy.Calculate(call.Price, usage, call.IsTitle, authoring);
        call.ReplaceUsage(calculated.InputTokens, calculated.OutputTokens, calculated.CacheReadTokens,
            calculated.CacheWrite5MinutesTokens, calculated.CacheWrite1HourTokens, calculated.CacheWriteUnknownTokens,
            calculated.ReasoningTokens, calculated.IsEstimated, calculated.Cost);
        return Result.Success();
    }
    public async Task<Result> CompleteAsync(AssistantFinancialBinding binding, Guid operationId, CancellationToken ct)
    {
        await repository.LockAsync(binding, operationId, ct);
        var operation = await repository.GetOperationAsync(binding, operationId, ct);
        if (operation is null) return AssistantErrors.TurnNotFound;
        if (operation.State is AssistantFinancialState.Completed or AssistantFinancialState.Released) return Result.Success();
        if (operation.State == AssistantFinancialState.Reserved)
        {
            if (operation.UserId is { } userId)
            {
                if (operation.Funding == AssistantKeyFunding.PlatformKey)
                    (await repository.GetPlatformQuotaAsync(userId,
                        AssistantQuotaDayResolver.OrganizationOf(operation.Access, operation.ScopeTenantId), operation.DayUtc, ct)
                        ?? throw new InvalidOperationException("The reservation lost its quota.")).Release();
                else
                    (await repository.GetOwnQuotaAsync(userId, operation.DayUtc, ct)
                        ?? throw new InvalidOperationException("The reservation lost its quota.")).Release();
            }
        }
        else foreach (var call in await repository.ListCallsAsync(operationId, ct))
        {
            call.FinalizeUsage();
            if (operation.Access != Access.Platform && operation.UserId is not null && !operation.ContentDeleted) repository.Add(AssistantUsageFact.Create(operation, call));
        }
        operation.Complete(clock.GetUtcNow().UtcDateTime);
        if (budget is not null) await budget.StageAsync(operation, ct);
        return Result.Success();
    }
}
