using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools.Business;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed partial class AssistantTurnWriter
{
    internal async Task<Result> BeginCallAsync(Guid id, Guid lease, int sequence, CancellationToken ct)
    {
        var loaded = await LoadAsync(id, lease, true, ct, usesConsulted: true);
        if (loaded.IsFailure) return loaded.Error;
        var (turn, work) = loaded.Value;
        if (work.StopRequested || work.DeadlineAtUtc <= clock.GetUtcNow().UtcDateTime || work.CallStarted) return AssistantErrors.TurnInProgress;
        if (work.AuthoringHandoffKind is not null && (homeAuthoring is null || turn is not AssistantTurn local
            || (await homeAuthoring.ReadToolsAsync(local, work, ct)).Count == 0)) return AccessErrors.Wrong;
        var call = await usage.BeginCallAsync(Binding, id, sequence, false, ct, AssistantAuthoringTools.WasOffered(turn));
        if (call.IsFailure) return call.Error;
        if (!call.Value.IsNew) return AssistantErrors.TurnInProgress;
        if (!await signals.RenewAsync(work, clock.GetUtcNow().UtcDateTime, ct)) return AssistantErrors.TurnInProgress;
        work.BeginCall(sequence);
        return Result.Success();
    }
    internal async Task<Result<AssistantTitleCall?>> BeginTitleAsync(Guid id, Guid lease, CancellationToken ct)
    {
        var loaded = await LoadAsync(id, lease, true, ct, usesConsulted: true);
        if (loaded.IsFailure) return loaded.Error;
        var (turn, work) = loaded.Value;
        if (work.StopRequested || work.CallStarted || work.CallSequence >= AssistantTechnicalLimits.MaxCallsPerTurn)
            return Result.Success<AssistantTitleCall?>(null);
        var conversation = await turns.GetConversationAsync(Owner, Access, turn.ConversationId, null, ct);
        var price = await usage.ReadTitlePriceAsync(Binding, id, ct);
        if (conversation is null || conversation.Title is not null || conversation.IsTitleManual || price is null)
            return Result.Success<AssistantTitleCall?>(null);
        var call = await usage.BeginCallAsync(Binding, id, work.CallSequence + 1, true, ct);
        if (call.IsFailure) return call.Error;
        if (!call.Value.IsNew) return Result.Success<AssistantTitleCall?>(null);
        if (!await signals.RenewAsync(work, clock.GetUtcNow().UtcDateTime, ct)) return AssistantErrors.TurnInProgress;
        work.BeginCall(work.CallSequence + 1);
        var rows = await turns.ListMessagesAsync(Owner, Access, turn.ConversationId, ct, [turn.UserMessageId, turn.AssistantMessageId]);
        var system = Resources.AssistantTexts.ResourceManager.GetString("Runtime.TitlePrompt", System.Globalization.CultureInfo.GetCultureInfo(work.Culture))!;
        return new AssistantTitleCall(new AssistantChatBinding(work.Funding == AssistantKeyFunding.OwnKey ? AssistantMode.OwnKey : AssistantMode.PlatformKey,
            price.ModelId, price.ProviderModelId, AssistantEffort.Low), conversation.Version, work.CallSequence,
            [new(Microsoft.Extensions.AI.ChatRole.System, system), new(Microsoft.Extensions.AI.ChatRole.User, string.Join("\n", rows.Select(row => row.PromptText())))]);
    }
    internal async Task<Result> FinishTitleAsync(Guid id, Guid lease, uint version, string? title, AssistantCallUsage? counts, CancellationToken ct)
    {
        var loaded = await LoadAsync(id, lease, true, ct);
        if (loaded.IsFailure) return loaded.Error;
        var (turn, work) = loaded.Value;
        if (counts is not null)
        {
            var recorded = await usage.RecordUsageAsync(Binding, id, work.CallSequence, counts, ct);
            if (recorded.IsFailure) return recorded;
        }
        work.EndCall();
        await signals.RenewAsync(work, clock.GetUtcNow().UtcDateTime, ct);
        // El título también sale de la respuesta: sin permiso para lo consultado queda el de siempre, lo que escribió la persona.
        if (_consulted.Count > 0 && (await policy.AuthorizeAsync(_consulted, ct)).IsFailure) title = null;
        var conversation = await turns.GetConversationAsync(Owner, Access, turn.ConversationId, null, ct);
        var normalized = title?.Trim().Trim('"');
        if (string.IsNullOrWhiteSpace(normalized) || normalized.Length > Domain.Common.TextLimits.AssistantTitle)
        {
            var rows = await turns.ListMessagesAsync(Owner, Access, turn.ConversationId, ct, [turn.UserMessageId]);
            normalized = rows.SingleOrDefault()?.PromptText().Trim();
            if (normalized?.Length > Domain.Common.TextLimits.AssistantTitle) normalized = normalized[..Domain.Common.TextLimits.AssistantTitle];
        }
        if (conversation is not null && !string.IsNullOrWhiteSpace(normalized) && normalized.Length <= Domain.Common.TextLimits.AssistantTitle
            && conversation.TrySetAutomaticTitle(normalized, version, clock.GetUtcNow().UtcDateTime))
            Append(turn, "title", new AssistantTitleEventResponse(turn.ConversationId, normalized, 0));
        return Result.Success();
    }
}
