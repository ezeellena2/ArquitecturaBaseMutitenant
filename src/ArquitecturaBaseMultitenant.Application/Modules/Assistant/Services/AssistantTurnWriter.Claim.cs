using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed partial class AssistantTurnWriter
{
    internal async Task<Result<AssistantTurnExecution>> ClaimAsync(Guid id, Guid lease, CancellationToken ct)
    {
        var loaded = await LoadAsync(id, null, true, ct);
        if (loaded.IsFailure) return loaded.Error;
        var (turn, work) = loaded.Value;
        var recover = work.CallStarted || work.CallSequence != 0 || work.StopRequested || work.DeadlineAtUtc <= clock.GetUtcNow().UtcDateTime;
        if (!work.Claim(lease, clock.GetUtcNow().UtcDateTime, options.Value.LeaseDuration)) return AssistantErrors.TurnInProgress;
        var admitted = await durable.GetByIdAsync(Owner, Access, turn.BindingId, ct)
            ?? throw new InvalidOperationException("The admitted turn binding is missing.");
        turn.CaptureAdmissionVersion(admitted.Version);
        turn.Finish("Running");
        IReadOnlyList<AssistantMessageResponse> messages = [];
        if (!recover)
        {
            var metadata = (await turns.ListHistoryPrivacyAsync(Owner, Access, turn.ConversationId, ct))
                .Where(message => turn.ContextMessageIds.Contains(message.Id)).ToArray();
            if (metadata.Length != turn.ContextMessageIds.Length || !AssistantTurnPreparationBuilder.HasKnownProvenance(metadata))
                return AssistantErrors.ConversationNotFound;
            // Un mensaje del contexto que cambió una versión más nueva no se arma: el turno se cierra, sin leerlo (0064 §6).
            if (!AssistantTurnPreparationBuilder.IsReadable(metadata)) return AssistantErrors.ConversationUnavailable;
            var contextSubjects = metadata.SelectMany(message => message.SubjectUserIds).Distinct().ToArray();
            if (contextSubjects.Except(admitted.SubjectUserIds).Any()) return AssistantErrors.ConversationNotFound;
            var safe = await privacy.CheckAsync(Owner, contextSubjects, ct);
            if (safe.IsFailure) return safe.Error;
            messages = await turns.ListMessagesAsync(Owner, Access, turn.ConversationId, ct, turn.ContextMessageIds);
            if (messages.Count != turn.ContextMessageIds.Length) return AssistantErrors.ConversationNotFound;
            safe = await privacy.CheckAsync(Owner, contextSubjects, ct);
            if (safe.IsFailure) return safe.Error;
        }
        var prompt = new List<Microsoft.Extensions.AI.ChatMessage>();
        if (!recover)
        {
            var system = Resources.AssistantTexts.ResourceManager.GetString("Runtime.SystemPrompt", System.Globalization.CultureInfo.GetCultureInfo(work.Culture))
                ?? throw new InvalidOperationException("The assistant system resource is missing.");
            prompt.Add(new(Microsoft.Extensions.AI.ChatRole.System, system));
            foreach (var message in messages.Where(row => row.Id != turn.AssistantMessageId))
                prompt.Add(new(message.Role == AssistantMessageRole.User ? Microsoft.Extensions.AI.ChatRole.User : Microsoft.Extensions.AI.ChatRole.Assistant, message.Text));
        }
        return new AssistantTurnExecution(id, lease, prompt, [], new AssistantChatBinding(
            work.Funding == AssistantKeyFunding.OwnKey ? AssistantMode.OwnKey : AssistantMode.PlatformKey,
            work.ModelId, work.ProviderModelId, Enum.Parse<AssistantEffort>(work.Effort)), recover, turn.ConversationId,
            messages.Where(row => row.Id != turn.AssistantMessageId).ToArray(), work.DeadlineAtUtc,
            recover ? null : new AssistantRequestPlace(work.Culture, work.TimeZoneId),
            // 0068 §6: lo que selló el turno al aceptarlo; solo se proponen esas, y cada llamada vuelve a autorizar.
            recover || turn is not AssistantTurn local ? null : local.ReadOfferedActions());
    }
}
