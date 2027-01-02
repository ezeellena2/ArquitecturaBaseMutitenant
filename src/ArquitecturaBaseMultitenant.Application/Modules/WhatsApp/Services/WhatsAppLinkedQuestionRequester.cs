using System.Security.Cryptography;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Une una pregunta almacenada en Internos, con todo lo que se escribió de corrido, con el turno privado de la misma persona y organización.</summary>
internal sealed class WhatsAppLinkedQuestionRequester(IExecutionActorContext actors, WhatsAppAssistantAccessGuard access,
    IWhatsAppConversationReader messages, IIdempotentRequestScope attempts, IEnumerable<ILinkedPersonAssistant> assistants,
    TimeProvider clock)
{
    // Lo que preguntó antes de permitirlo espera una hora y se contesta solo.
    private static readonly TimeSpan PendingQuestion = TimeSpan.FromHours(1);

    internal async Task<Result<LinkedPersonTurn>> AskAsync(WhatsAppAssistantGrant grant, Guid messageId, CancellationToken ct,
        LinkedPersonSelection? selection = null, IReadOnlyList<Guid>? burst = null)
    {
        ct.ThrowIfCancellationRequested();
        if (actors.Actor is not { } actor || assistants.SingleOrDefault() is not { } assistant
            || await QuestionAsync(actor, grant, messageId, ct) is not { } message)
            return AccessErrors.Wrong;

        if (string.IsNullOrWhiteSpace(TextOf(message))) return AccessErrors.Wrong;
        var text = await JoinAsync(actor, grant, message, burst ?? [], ct);
        var origin = new LinkedPersonOrigin(grant.ChatId, messageId, grant.PeriodId, grant.PhoneId, grant.AllowedAtUtc);
        var body = JsonSerializer.SerializeToUtf8Bytes(new { grant, messageId, text, selection });
        var request = new IdempotentRequest(messageId, Convert.ToHexStringLower(SHA256.HashData(body)), "whatsapp:linked-question:v1");
        Result<LinkedPersonTurn> result;
        using (attempts.Enter(request))
            result = await assistant.AskAsync(new(origin, text) { Selection = selection }, ct);
        ct.ThrowIfCancellationRequested();
        if (result.IsFailure) return result.Error;
        var turn = result.Value;
        if (turn.Origin != origin || turn.AccountId != grant.UserId || turn.TenantId != grant.TenantId
            || turn.RequestId != messageId || turn.TurnId == Guid.Empty || turn.ConversationId == Guid.Empty
            || await CurrentAsync(actor, grant, message, ct) is null)
            return AccessErrors.Wrong;
        return turn;
    }

    /// <summary>En el orden en que se escribió. Uno que se borró o que no es de esa persona se saltea: el que disparó el turno está siempre.</summary>
    private async Task<string> JoinAsync(ExecutionActor actor, WhatsAppAssistantGrant grant, WhatsAppChatMessageResponse trigger,
        IReadOnlyList<Guid> burst, CancellationToken ct)
    {
        var parts = new List<string>();
        foreach (var id in burst.Where(id => id != trigger.Id).Take(WhatsAppPersonBurstPolicy.MaxLines))
            if (await QuestionAsync(actor, grant, id, ct) is { } message && TextOf(message) is { } text && !string.IsNullOrWhiteSpace(text))
                parts.Add(text);
        parts.Add(TextOf(trigger)!);
        return string.Join('\n', parts);
    }

    private static string? TextOf(WhatsAppChatMessageResponse message) =>
        message.Kind == WhatsAppChatMessageKind.Text ? message.Text : message.Transcript;

    internal async Task<Result<LinkedPersonAnswer>> ReadAsync(LinkedPersonTurn turn, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (actors.Actor is not { } actor || assistants.SingleOrDefault() is not { } assistant
            || turn.Origin is not { } origin || turn.RequestId != origin.MessageId
            || turn.TurnId == Guid.Empty || turn.ConversationId == Guid.Empty)
            return AccessErrors.Wrong;
        var grant = new WhatsAppAssistantGrant(turn.TenantId, origin.ChatId, turn.AccountId, origin.PeriodId,
            origin.PhoneId, origin.AllowedAtUtc);
        if (await QuestionAsync(actor, grant, origin.MessageId, ct) is not { } message) return AccessErrors.Wrong;

        WhatsAppAssistantAccessRow? current = null;
        var result = await assistant.ReadAsync(turn, async token =>
        {
            current = await CurrentAsync(actor, grant, message, token);
            return current is not null;
        }, ct);
        ct.ThrowIfCancellationRequested();
        if (result.IsFailure) return result.Error;
        if (current is null || !Matches(actor, grant) || !InWindow(message)) return AccessErrors.Wrong;

        // En coexistencia solo corresponde el enlace a la app, nunca copiar el texto al teléfono compartido.
        var answer = result.Value;
        return !current.Coexistence && answer.State == LinkedPersonAnswerState.Complete
            ? answer : new LinkedPersonAnswer(answer.State, null);
    }

    private async Task<WhatsAppChatMessageResponse?> QuestionAsync(ExecutionActor actor, WhatsAppAssistantGrant grant,
        Guid messageId, CancellationToken ct)
    {
        if (messageId == Guid.Empty || grant.AllowedAtUtc.Kind != DateTimeKind.Utc || grant.AllowedAtUtc == default
            || !Matches(actor, grant) || await access.CheckAsync(grant.ChatId, grant.UserId, grant, ct) is null)
            return null;

        ct.ThrowIfCancellationRequested();
        if (!Matches(actor, grant)) return null;
        var message = await messages.FindMessageAsync(WhatsAppInbox.Internal, grant.ChatId, messageId, ct);
        ct.ThrowIfCancellationRequested();
        if (message is not { Direction: WhatsAppMessageDirection.Inbound, Status: WhatsAppChatMessageStatus.Received }
            || message.Id != messageId || message.CreatedAtUtc.Kind != DateTimeKind.Utc || message.CreatedAtUtc < grant.AllowedAtUtc - PendingQuestion
            || message is not ({ Kind: WhatsAppChatMessageKind.Text }
                or { Kind: WhatsAppChatMessageKind.Media, MediaKind: WhatsAppMediaKind.Audio, TranscriptionFailed: not true })
            || !Matches(actor, grant) || !InWindow(message))
            return null;
        return message;
    }

    private async Task<WhatsAppAssistantAccessRow?> CurrentAsync(ExecutionActor actor, WhatsAppAssistantGrant grant,
        WhatsAppChatMessageResponse message, CancellationToken ct)
    {
        if (!Matches(actor, grant)) return null;
        var current = await access.CheckAsync(grant.ChatId, grant.UserId, grant, ct);
        ct.ThrowIfCancellationRequested();
        return Matches(actor, grant) && InWindow(message) ? current : null;
    }

    private bool InWindow(WhatsAppChatMessageResponse message)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        return message.CreatedAtUtc <= now && message.CreatedAtUtc > now - WhatsAppChatBase.Window;
    }

    private bool Matches(ExecutionActor actor, WhatsAppAssistantGrant grant) =>
        actor.Channel == CapabilityChannel.WhatsApp && actor.Access == Access.Business && actor.TenantKind == TenantKind.Business
        && actor.OwnerUserId == grant.UserId && actor.TenantId == grant.TenantId && actors.Actor == actor;
}
