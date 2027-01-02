using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools.Business;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Admite la consulta de la persona y deja el turno listo para su procesamiento.</summary>
internal sealed class AssistantTurnRequester(IAssistantTurnRepository turns, IAssistantDurableRepository durable,
    IIdempotentRequestContext requests, IAssistantConfigurationPolicy configuration, AssistantLimitGuard limits,
    AssistantTurnPreparationBuilder preparation, AssistantTurnAdmissionGuard admission, AssistantTurnSignalIssuer signals, TimeProvider clock)
{
    internal Task<Result<AssistantTurnPreparation>> PrepareAsync(Guid? conversationId, CancellationToken ct,
        AssistantMessageContextInput? context = null, bool channel = false) => preparation.BuildAsync(conversationId, ct, context, channel);

    internal async Task<Result<AssistantTurnAdmission>> AdmitAsync(Guid conversationId, SendAssistantMessageRequest input,
        AssistantTurnPreparation prepared, CancellationToken ct, AssistantPersonAdmission? person = null)
    {
        var actor = prepared.Actor;
        var request = requests.Request ?? throw new InvalidOperationException("A durable request is required.");
        var locked = await admission.LockAdmissionAsync(prepared, request.Key, conversationId, ct);
        if (locked.IsFailure) return locked.Error;
        if (await durable.GetByKeyAsync(actor.OwnerUserId, actor.Access, request.Key, ct) is { } existing)
            return existing.BodyHash != request.BodyHash || existing.Route != request.Route ? RequestErrors.IdempotencyKeyReused : RequestErrors.InProgress;
        var conversation = person?.Created
            ?? await turns.GetConversationAsync(actor.OwnerUserId, actor.Access, conversationId, input.ConversationVersion, ct);
        if (conversation is null) return AssistantErrors.ConversationNotFound;
        if (conversation.Version != input.ConversationVersion) throw new ConcurrencyConflictException();
        if (await turns.FindActiveAsync(actor.OwnerUserId, actor.Access, conversationId, ct) is not null) return AssistantErrors.TurnInProgress;
        var attachmentIds = input.AttachmentIds ?? [];
        var message = await admission.AdmitMessageAsync(conversationId, input, prepared, ct);
        if (message.IsFailure) return message.Error;
        var authoring = await preparation.ResolveAuthoringAsync(actor, conversationId, attachmentIds, input.AuthoringKind, ct);
        if (authoring.IsFailure) return authoring.Error;
        var authored = authoring.Value;
        var resolved = await ResolveConfigurationAsync(authored, ct);
        if (resolved.IsFailure) return resolved.Error;
        var config = resolved.Value;
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var turn = turns.Add(conversationId, actor.Access, nowUtc);
        var reserved = await limits.ReserveAsync(new AssistantFinanceAdmission(turn.Id,
            new AssistantFinancialBinding(actor.OwnerUserId, actor.Access, actor.TenantId), config.Mode, config.DailyMessageLimit,
            config.MonthlyBudget, prepared.OrganizationTimeZoneId, AssistantPriceSnapshotBuilder.Build(config.Model, config.Reference),
            conversation.Title is null && prepared.History.Count == 0 ? config.TitlePrice : null, OffersAuthoring: authored is not null), ct);
        if (reserved.IsFailure) return reserved.Error;
        var userMessage = turns.AddMessage(conversationId, actor.Access, "User", "Complete", message.Value.Text, nowUtc,
            contextJson: person is null ? message.Value.Context : AssistantMessageContextStorage.SerializeChannel(person.Origin, input.Choice));
        if (input.AudioRequestId is { } requestId) admission.AttachAudioToMessage(userMessage, requestId);
        await turns.BindAttachmentsAsync(actor.OwnerUserId, actor.Access, conversationId, userMessage, attachmentIds, ct);
        var assistantMessage = turns.AddMessage(conversationId, actor.Access, "Assistant", "Generating", null, nowUtc.AddTicks(10), prepared.Subjects);
        var reference = new IdempotentReference("assistant.turn", Guid.Empty, 200, null);
        var binding = durable.Add(actor.OwnerUserId, actor.Access, request, conversationId, reference,
            AssistantTurnJson.Serialize(turn.Id), null, nowUtc, prepared.Subjects);
        turn.Bind(userMessage, assistantMessage, binding.Id);
        turn.CaptureContext(prepared.History.Select(message => message.Id).Append(userMessage).ToArray());
        if (person?.Created is null) turns.Touch(conversation, nowUtc);
        var seal = await SealAsync(turn, prepared, authored, config.Model.ProviderModelId, person is not null, ct);
        var includesAudio = input.AudioRequestId is not null || await admission.HasAudioAsync(actor, conversationId, ct);
        turns.Add(AssistantTurnWork.Create(turn.Id, actor.OwnerUserId, actor.Access, actor.TenantId, actor.TenantKind,
            actor.Culture, actor.TimeZoneId, actor.SessionStartedAtUtc, config.Model.Id, config.Model.ProviderModelId,
            config.Effort.ToString(), reserved.Value.Funding, nowUtc, nowUtc.Add(prepared.TurnTimeout), seal.Actions > 0, includesAudio,
            offersAuthoring: authored is not null, offersAuthoringHandoff: seal.Handoff, hasContext: prepared.ContextJson is not null,
            hasCompanyChoice: input.Choice is not null, channel: person is null ? null : AssistantTurnChannel.WhatsApp));
        await signals.EnqueueAsync(turn.Id, actor.OwnerUserId, ct);
        return new AssistantTurnAdmission(reference with { Id = binding.Id }, turn.Id);
    }

    private async Task<Result<AssistantRuntimeConfiguration>> ResolveConfigurationAsync(AssistantAuthoringAdmission? authored, CancellationToken ct)
    {
        if (authored is not null) return authored.Configuration;
        var resolved = await configuration.ResolveAsync(ct);
        // La clave ilegible y el proveedor desconocido son códigos del turno (0064 §6 y §7), no de HTTP: antes del stream, el
        // asistente no está configurado, como dice su estado.
        return resolved.IsFailure && resolved.Error.Code is AssistantErrors.ProviderKeyUnreadableCode or AssistantErrors.ProviderUnsupportedProviderCode
            ? AssistantErrors.SettingsNotConfigured : resolved;
    }

    /// <summary>
    /// 0068 §6: el turno sella lo preparado que pasó la calificación con su modelo, y con acciones va en la versión 2 del motor: una
    /// copia anterior no sabe ofrecerlas y no lo toma (0064 §6). Una pregunta de un canal solo ofrece acciones: armar un formulario tiene ahí
    /// su propio camino.
    /// </summary>
    private async Task<(int Actions, bool Handoff)> SealAsync(IAssistantTurn turn, AssistantTurnPreparation prepared,
        AssistantAuthoringAdmission? authored, string providerModelId, bool channel, CancellationToken ct)
    {
        IReadOnlySet<string> handoff = authored is null && !channel ? await preparation.OfferHomeAuthoringAsync(prepared.Actor, ct)
            : new HashSet<string>(StringComparer.Ordinal);
        if (turn is not AssistantTurn local) return (0, handoff.Count > 0);
        var offered = preparation.Seal(prepared, providerModelId);
        local.OfferActions(authored is null ? [.. offered, .. AssistantHomeAuthoringTool.Seal(handoff)]
            : [.. offered, .. AssistantAuthoringTools.Seal(authored.Keys)]);
        return (offered.Count, handoff.Count > 0);
    }

    internal async Task<Result> StopAsync(Guid conversationId, Guid turnId, AssistantTurnPreparation prepared, CancellationToken ct)
    {
        var actor = prepared.Actor;
        var allowed = await admission.LockConversationAsync(actor, Guid.Empty, conversationId, ct);
        if (allowed.IsFailure) return allowed;
        var turn = await turns.GetAsync(actor.OwnerUserId, actor.Access, turnId, true, ct);
        if (turn is null || turn.ConversationId != conversationId) return AssistantErrors.TurnNotFound;
        var work = await turns.GetWorkAsync(turnId, true, ct);
        if (work is null) return AssistantErrors.TurnNotFound;
        if (!work.IsTerminal)
        {
            work.RequestStop();
            admission.NotifyStopAfterCommit(turnId);
            signals.StageNotice(actor.OwnerUserId, turnId);
            // KAN-708: la que esperaba su lugar no corre en ninguna copia: se despierta para cerrarse ya.
            await signals.WakeStoppedAsync(work, clock.GetUtcNow().UtcDateTime, ct);
        }
        return Result.Success();
    }

    internal Task<Guid?> ActiveAsync(Guid owner, Domain.Users.Access access, Guid id, CancellationToken ct) => turns.FindActiveAsync(owner, access, id, ct);
}

/// <summary>Lo propio de una pregunta que llegó por un canal: su origen y, si empieza una conversación, la que se guarda con ella.</summary>
internal sealed record AssistantPersonAdmission(LinkedPersonOrigin Origin, AssistantConversation? Created);
