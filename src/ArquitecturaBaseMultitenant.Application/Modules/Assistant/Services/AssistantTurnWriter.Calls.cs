using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed partial class AssistantTurnWriter
{
    internal async Task<Result> BeginCallAsync(Guid id, Guid lease, int sequence, CancellationToken ct)
    {
        var loaded = await LoadAsync(id, lease, true, ct);
        if (loaded.IsFailure) return loaded.Error;
        var (_, work) = loaded.Value;
        if (work.StopRequested || work.DeadlineAtUtc <= clock.GetUtcNow().UtcDateTime || work.CallStarted) return AssistantErrors.TurnInProgress;
        var call = await usage.BeginCallAsync(Binding, id, sequence, false, ct);
        if (call.IsFailure) return call.Error;
        if (!call.Value.IsNew) return AssistantErrors.TurnInProgress;
        work.BeginCall(sequence); work.Renew(clock.GetUtcNow().UtcDateTime, options.Value.LeaseDuration);
        return Result.Success();
    }
    internal async Task<Result<AssistantTitleCall?>> BeginTitleAsync(Guid id, Guid lease, CancellationToken ct)
    {
        var loaded = await LoadAsync(id, lease, true, ct);
        if (loaded.IsFailure) return loaded.Error;
        var (turn, work) = loaded.Value;
        if (work.StopRequested || work.CallStarted || work.CallSequence >= AssistantTechnicalLimits.MaxCallsPerTurn)
            return Result.Success<AssistantTitleCall?>(null);
        var conversation = await turns.GetConversationAsync(Owner, Access, turn.ConversationId, null, ct);
        var operation = await finance.GetOperationAsync(Binding, id, ct);
        if (conversation is null || conversation.Title is not null || conversation.IsTitleManual || operation?.TitlePrice is not { } price)
            return Result.Success<AssistantTitleCall?>(null);
        var call = await usage.BeginCallAsync(Binding, id, work.CallSequence + 1, true, ct);
        if (call.IsFailure) return call.Error;
        if (!call.Value.IsNew) return Result.Success<AssistantTitleCall?>(null);
        work.BeginCall(work.CallSequence + 1); work.Renew(clock.GetUtcNow().UtcDateTime, options.Value.LeaseDuration);
        var rows = await turns.ListMessagesAsync(Owner, Access, turn.ConversationId, ct, [turn.UserMessageId, turn.AssistantMessageId]);
        var system = Resources.AssistantTexts.ResourceManager.GetString("Runtime.TitlePrompt", System.Globalization.CultureInfo.GetCultureInfo(work.Culture))!;
        return new AssistantTitleCall(new AssistantChatBinding(work.Funding == AssistantKeyFunding.OwnKey ? AssistantMode.OwnKey : AssistantMode.PlatformKey,
            price.ModelId, price.ProviderModelId, AssistantEffort.Low), conversation.Version, work.CallSequence,
            [new(Microsoft.Extensions.AI.ChatRole.System, system), new(Microsoft.Extensions.AI.ChatRole.User, string.Join("\n", rows.Select(row => row.Text)))]);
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
        work.EndCall(); work.Renew(clock.GetUtcNow().UtcDateTime, options.Value.LeaseDuration);
        var conversation = await turns.GetConversationAsync(Owner, Access, turn.ConversationId, null, ct);
        var normalized = title?.Trim().Trim('"');
        if (string.IsNullOrWhiteSpace(normalized) || normalized.Length > Domain.Common.TextLimits.AssistantTitle)
        {
            var rows = await turns.ListMessagesAsync(Owner, Access, turn.ConversationId, ct, [turn.UserMessageId]);
            normalized = rows.SingleOrDefault()?.Text?.Trim();
            if (normalized?.Length > Domain.Common.TextLimits.AssistantTitle) normalized = normalized[..Domain.Common.TextLimits.AssistantTitle];
        }
        if (conversation is not null && !string.IsNullOrWhiteSpace(normalized) && normalized.Length <= Domain.Common.TextLimits.AssistantTitle
            && conversation.TrySetAutomaticTitle(normalized, version, clock.GetUtcNow().UtcDateTime))
            Append(turn, "title", new AssistantTitleEventResponse(turn.ConversationId, normalized, 0));
        return Result.Success();
    }
}
