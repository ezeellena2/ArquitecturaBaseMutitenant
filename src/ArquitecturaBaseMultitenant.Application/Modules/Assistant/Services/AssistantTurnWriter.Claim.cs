using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools.Business;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Toma el turno y reconstruye la consulta autorizada, incluida la selección de empresa cuando corresponda.</summary>
internal sealed partial class AssistantTurnWriter
{
    internal async Task<Result<AssistantTurnExecution>> ClaimAsync(Guid id, Guid lease, CancellationToken ct)
    {
        var loaded = await LoadAsync(id, null, true, ct);
        if (loaded.IsFailure) return loaded.Error;
        var (turn, work) = loaded.Value;
        var handoff = work.AuthoringHandoffKind is not null;
        var resume = handoff && await usage.IsAuthoringCheckpointAsync(Binding, id, work.CallSequence, ct);
        var recover = work.CallStarted || work.CallSequence != 0 && !resume || work.StopRequested || work.DeadlineAtUtc <= clock.GetUtcNow().UtcDateTime;
        if (!await signals.ClaimAsync(work, lease, clock.GetUtcNow().UtcDateTime, ct)) return AssistantErrors.TurnInProgress;
        var admitted = await durable.GetByIdAsync(Owner, Access, turn.BindingId, ct)
            ?? throw new InvalidOperationException("The admitted turn binding is missing.");
        turn.CaptureAdmissionVersion(admitted.Version);
        turn.Finish("Running");
        IReadOnlyList<AssistantMessageResponse> messages = [];
        if (!recover)
        {
            var verified = await LoadVerifiedContextMessagesAsync(turn, admitted.SubjectUserIds, ct);
            if (verified.IsFailure) return verified.Error;
            messages = verified.Value;
        }
        var prompt = recover ? [] : BuildClaimPrompt(work, turn, messages, handoff);
        IReadOnlyList<string> sealedKeys = recover || turn is not AssistantTurn local ? [] : local.ReadOfferedActions();
        var authoring = handoff && !recover && homeAuthoring is not null && turn is AssistantTurn authoringTurn
            ? await homeAuthoring.ReadToolsAsync(authoringTurn, work, ct) : AssistantAuthoringTools.ReadSealed(sealedKeys);
        if (handoff && !recover && authoring.Count == 0) return AccessErrors.Wrong;
        var offeredHandoff = !handoff && !recover && work.EngineVersion >= AssistantTurnWork.HomeAuthoringHandoffEngineVersion
            ? AssistantHomeAuthoringTool.ReadSealed(sealedKeys) : null;
        var binding = new AssistantChatBinding(
            work.Funding == AssistantKeyFunding.OwnKey ? AssistantMode.OwnKey : AssistantMode.PlatformKey,
            work.ModelId, work.ProviderModelId, Enum.Parse<AssistantEffort>(work.Effort))
        { OffersAuthoring = authoring.Count > 0 };
        return await BindChoiceAsync(new AssistantTurnExecution(id, lease, prompt, [], binding, recover, turn.ConversationId,
            messages.Where(row => row.Id != turn.AssistantMessageId).ToArray(), work.DeadlineAtUtc,
            recover ? null : new AssistantRequestPlace(work.Culture, work.TimeZoneId),
            handoff ? [] : AssistantAuthoringTools.WithoutAuthoring(sealedKeys))
        {
            OfferedAuthoring = authoring,
            OfferedHomeHandoff = offeredHandoff,
            CanContinueAuthoring = offeredHandoff is { Count: > 0 }
                && turn is AssistantTurn previous && homeAuthoring is not null && await homeAuthoring.CanContinueAsync(previous, work, ct),
            StartCallSequence = resume ? work.CallSequence + 1 : 1,
            MaxOutputTokens = AssistantCostPolicy.OutputTokens(title: false, authoring: binding.OffersAuthoring),
        }, turn, work, ct);
    }

    private async Task<Result<AssistantTurnExecution>> BindChoiceAsync(AssistantTurnExecution claimed, IAssistantTurn turn,
        AssistantTurnWork work, CancellationToken ct)
    {
        if (claimed.RecoverOnly) return claimed;
        var messages = claimed.ContextMessages ?? [];
        var user = messages.SingleOrDefault(row => row.Id == turn.UserMessageId && row.Role == AssistantMessageRole.User);
        if (user?.Selection is not { } selection)
            return work.EngineVersion == AssistantTurnWork.CompanyChoiceEngineVersion ? AssistantErrors.QuickQueryNotAvailable : claimed;
        if (work.EngineVersion != AssistantTurnWork.CompanyChoiceEngineVersion && work.Channel is null) return AssistantErrors.QuickQueryNotAvailable;
        var offer = messages.SingleOrDefault(row => row.Id == selection.MessageId);
        var resolved = await AssistantCompanyChoicePolicy.ResolveAsync(policy, offer, selection, ct);
        if (resolved.IsFailure) return resolved.Error;
        var question = messages.SingleOrDefault(row => row.Id == offer!.ChoiceOrigin!.QuestionId && row.Role == AssistantMessageRole.User);
        if (question is null) return AssistantErrors.QuickQueryNotAvailable;
        // Si se eligió una pregunta anterior, no se mezclan ni sus datos ni sus herramientas con las posteriores.
        return claimed with
        {
            Messages = BuildClaimPrompt(work, turn, [question, offer!, user with { Text = resolved.Value.Label }], false),
            PendingChoice = resolved.Value,
            ContextMessages = null,
            OfferedActions = [],
            OfferedAuthoring = null,
            OfferedHomeHandoff = null,
            CanContinueAuthoring = false,
        };
    }

    private async Task<Result<IReadOnlyList<AssistantMessageResponse>>> LoadVerifiedContextMessagesAsync(
        IAssistantTurn turn, IReadOnlyCollection<Guid> admittedSubjectUserIds, CancellationToken ct)
    {
        var metadata = (await turns.ListHistoryPrivacyAsync(Owner, Access, turn.ConversationId, ct))
            .Where(message => turn.ContextMessageIds.Contains(message.Id)).ToArray();
        if (metadata.Length != turn.ContextMessageIds.Length || !AssistantTurnPreparationBuilder.HasKnownProvenance(metadata))
            return AssistantErrors.ConversationNotFound;
        // Un mensaje del contexto que cambió una versión más nueva no se arma: el turno se cierra, sin leerlo (0064 §6).
        if (!AssistantTurnPreparationBuilder.IsReadable(metadata)) return AssistantErrors.ConversationUnavailable;
        var contextSubjects = metadata.SelectMany(message => message.SubjectUserIds).Distinct().ToArray();
        var contextMemberSubjects = metadata.SelectMany(message => message.SubjectMemberIds ?? []).Distinct().ToArray();
        if (contextSubjects.Except(admittedSubjectUserIds).Any()) return AssistantErrors.ConversationNotFound;
        var safe = await privacy.CheckAsync(Owner, contextSubjects, ct);
        if (safe.IsFailure) return safe.Error;
        var membersSafe = await policy.CheckMemberSubjectsAsync(Access, contextMemberSubjects, ct);
        if (membersSafe.IsFailure) return membersSafe.Error;
        var messages = await turns.ListMessagesAsync(Owner, Access, turn.ConversationId, ct, turn.ContextMessageIds);
        if (messages.Count != turn.ContextMessageIds.Length) return AssistantErrors.ConversationNotFound;
        safe = await privacy.CheckAsync(Owner, contextSubjects, ct);
        if (safe.IsFailure) return safe.Error;
        membersSafe = await policy.CheckMemberSubjectsAsync(Access, contextMemberSubjects, ct);
        if (membersSafe.IsFailure) return membersSafe.Error;
        // Los adjuntos del historial no restringen una petición posterior de la persona.
        NeedsScreen = messages.Any(row => row.Id == turn.UserMessageId && row.Attachments.Count > 0);
        return Result.Success(messages);
    }

    private static List<Microsoft.Extensions.AI.ChatMessage> BuildClaimPrompt(AssistantTurnWork work, IAssistantTurn turn,
        IReadOnlyList<AssistantMessageResponse> messages, bool handoff)
    {
        var prompt = new List<Microsoft.Extensions.AI.ChatMessage>();
        var system = Resources.AssistantTexts.ResourceManager.GetString("Runtime.SystemPrompt", System.Globalization.CultureInfo.GetCultureInfo(work.Culture))
            ?? throw new InvalidOperationException("The assistant system resource is missing.");
        if (!handoff)
        {
            var culture = System.Globalization.CultureInfo.GetCultureInfo(work.Culture);
            system += "\n" + DisplayFormatter.FormatResource(Resources.AssistantTexts.GetIn("Runtime.ReadLimits", culture),
                culture, CapabilityLimits.MaxInteger, CapabilityLimits.MaxTextLength);
        }
        if (work.Channel is not null)
            system += "\n\n" + Resources.AssistantTexts.GetIn(turn is AssistantTurn local && AssistantAuthoringTools.WithoutAuthoring(local.ReadOfferedActions()).Count > 0
                ? "Runtime.PersonChannelActions" : "Runtime.PersonChannel", System.Globalization.CultureInfo.GetCultureInfo(work.Culture));
        if (handoff)
        {
            var qualified = Resources.AssistantTexts.ResourceManager.GetString("Runtime.HomeQualifiedAuthoring",
                System.Globalization.CultureInfo.GetCultureInfo(work.Culture))
                ?? throw new InvalidOperationException("The authoring system resource is missing.");
            system += "\n\n" + qualified;
        }
        // Lo que recibe de la pantalla no se explica solo: sin esto, «hay un filtro» al lado de los datos parece decir que ya vienen filtrados.
        else if (messages.LastOrDefault(row => row.Role == AssistantMessageRole.User)?.Context is not null)
            system += "\n\n" + Resources.AssistantTexts.GetIn("Runtime.ScreenContext", System.Globalization.CultureInfo.GetCultureInfo(work.Culture));
        prompt.Add(new(Microsoft.Extensions.AI.ChatRole.System, system));
        foreach (var message in messages.Where(row => row.Id != turn.AssistantMessageId))
            prompt.Add(new(message.Role == AssistantMessageRole.User ? Microsoft.Extensions.AI.ChatRole.User : Microsoft.Extensions.AI.ChatRole.Assistant, message.PromptText()));
        return prompt;
    }
}
