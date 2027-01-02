using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed class AssistantAgentSimulationWriter(IAssistantTurnRepository turns, AssistantLimitGuard limits,
    AssistantUsageWriter usage, AssistantChannelWorkFinalizer finalizer, AssistantSnapshotPrivacyGuard privacy, AssistantRuntimePolicy runtime, TimeProvider clock)
{
    internal async Task<Result<AssistantTurnWork>> BeginAsync(Guid id, ExecutionActor actor, AssistantChannelModel model,
        AssistantRequestPlace place, int dailyLimit, CancellationToken ct)
    {
        var visible = await privacy.LockAsync(actor.OwnerUserId, [], ct);
        if (visible.IsFailure) return visible.Error;
        var binding = new AssistantFinancialBinding(actor.OwnerUserId, actor.Access, actor.TenantId);
        var admission = await limits.ReserveAsync(new AssistantFinanceAdmission(id, binding, model.Binding.Mode, dailyLimit,
            model.Budget, place.TimeZoneId, model.Price, null, model.OffersAuthoring)
        { SingleCall = model.OffersAuthoring }, ct);
        if (admission.IsFailure) return admission.Error;
        var now = clock.GetUtcNow().UtcDateTime;
        var timeout = await runtime.TurnTimeoutAsync(ct);
        var deadline = now.Add(timeout);
        var work = AssistantTurnWork.Create(id, actor.OwnerUserId, actor.Access, actor.TenantId, actor.TenantKind, actor.Culture,
            actor.TimeZoneId, actor.SessionStartedAtUtc, model.Binding.ModelId, model.Binding.ProviderModelId,
            model.Binding.Effort.ToString(), admission.Value.Funding, now, deadline);
        _ = work.Claim(Guid.NewGuid(), now, timeout);
        var begun = await usage.BeginCallAsync(binding, id, 1, false, ct, model.OffersAuthoring);
        if (begun.IsFailure) return begun.Error;
        work.BeginCall(1);
        turns.Add(work);
        return work;
    }

    internal async Task<Result> FinishAsync(AssistantTurnWork work, AssistantFinancialBinding binding,
        AssistantChannelProviderResponse response, bool succeeded, CancellationToken ct, bool authoring = false)
    {
        var stored = await turns.GetWorkAsync(work.Id, true, ct);
        if (stored is null || stored.OwnerUserId != binding.UserId || stored.ScopeTenantId != binding.ScopeTenantId)
            return AssistantErrors.TurnNotFound;
        return await finalizer.FinishAsync(stored, binding, response, succeeded, ct, authoring);
    }
}
