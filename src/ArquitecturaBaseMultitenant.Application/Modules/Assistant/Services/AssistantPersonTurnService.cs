using System.Security.Cryptography;
using System.Text;
using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Time;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Resources;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.Logging;

using ActiveTurnKeys = ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence.UniqueKeys;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Lleva la pregunta de un canal al mismo motor del Inicio, con su cupo y su presupuesto. Cada chat tiene una conversación por día de la
/// organización. Dos preguntas a la vez la comparten: la segunda espera a que termine la primera.
/// </summary>
internal sealed class AssistantPersonTurnService(AssistantTurnRequester turns, IAssistantConversationReader conversations,
    IAssistantConversationRepository repository, IAssistantDurableRepository durable, AssistantQuotaDayResolver days, ITimeZoneService zones,
    DisplayFormatter formatter, IUnitOfWork unitOfWork, TimeProvider clock, ILogger<AssistantPersonTurnService> logger)
    : IAssistantPersonTurnService
{
    public Task<Result<LinkedPersonTurn>> AdmitAsync(ExecutionActor actor, LinkedPersonQuestion question,
        Func<CancellationToken, Task<bool>> isCurrent, CancellationToken ct) =>
        OperationLog.RunAsync<LinkedPersonTurn>(logger, clock, "AdmitPersonChannelQuestion", async () =>
        {
            if (actor.TenantId is not { } tenant) return AccessErrors.Wrong;
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            var zone = await days.ZoneAsync(actor.Access, actor.TimeZoneId, ct);
            var day = days.Of(tenant, nowUtc, zone).Day;
            var sinceUtc = zones.GetDayRangeUtc(day, zone).StartUtc;
            var title = DisplayFormatter.FormatResource(AssistantTexts.GetIn("Channel.Title", System.Globalization.CultureInfo.GetCultureInfo(actor.Culture)),
                System.Globalization.CultureInfo.GetCultureInfo(actor.Culture), formatter.FormatDate(day, await formatter.CreateAsync(actor.Culture, zone, ct)));
            var seen = await conversations.FindChannelConversationAsync(actor.OwnerUserId, question.Origin, sinceUtc, ct);
            if (Repeated(actor, question, seen) is { } repeated) return repeated;
            // Con una cuenta citada que empezó la baja, la del día no recibe otra pregunta: sigue en una nueva.
            var conversation = seen.ConversationId;
            var prepared = await turns.PrepareAsync(conversation, ct, channelAllowedAtUtc: question.Origin.AllowedAtUtc);
            if (prepared.IsFailure && conversation is not null)
                (conversation, prepared) = (null, await turns.PrepareAsync(null, ct, channelAllowedAtUtc: question.Origin.AllowedAtUtc));
            if (prepared.IsFailure) return Translate(prepared.Error);
            var admitted = await TryAdmitAsync(new(actor, question, seen, conversation, prepared.Value, sinceUtc, title, isCurrent), ct);
            return admitted.IsSuccess ? admitted : Translate(admitted.Error);
        });

    private async Task<Result<LinkedPersonTurn>> TryAdmitAsync(Attempt attempt, CancellationToken ct)
    {
        var (actor, origin) = (attempt.Actor, attempt.Question.Origin);
        try
        {
            return await unitOfWork.ExecuteInTransactionAsync<Result<LinkedPersonTurn>>(async token =>
            {
                // Un candado por chat: dos primeras preguntas del día no abren dos conversaciones.
                await durable.LockAsync(actor.OwnerUserId, actor.Access, ChatKey(origin.ChatId), null, token);
                var current = await conversations.FindChannelConversationAsync(actor.OwnerUserId, origin, attempt.SinceUtc, token);
                if (Repeated(actor, attempt.Question, current) is { } repeated) return repeated;
                // Otra pregunta del mismo chat entró antes: su cierre despierta a esta.
                if (current != attempt.Seen && current.ConversationId is not null) return LinkedPersonErrors.Busy;
                // La persona siguió esa conversación en la app. La cola vuelve a intentarlo y empieza otra.
                if (current != attempt.Seen) throw new ConcurrencyConflictException();
                var created = attempt.ConversationId is null ? Create(attempt) : null;
                var conversationId = created?.Id ?? attempt.ConversationId!.Value;
                var text = attempt.Question.Text.Length > TextLimits.AssistantMessage
                    ? attempt.Question.Text[..TextLimits.AssistantMessage] : attempt.Question.Text;
                var selection = attempt.Question.Selection is { } choice && created is null
                    ? new AssistantMessageChoiceInput(choice.MessageId, choice.ChoiceId) : null;
                var admitted = await turns.AdmitAsync(conversationId,
                    new SendAssistantMessageRequest(text, [], created?.Version ?? attempt.Seen.Version) { Choice = selection },
                    attempt.Prepared, token, new(origin, created));
                if (admitted.IsFailure) return admitted.Error;
                if (!await attempt.IsCurrent(token)) return AccessErrors.Wrong;
                return new LinkedPersonTurn(actor.TenantId!.Value, actor.OwnerUserId, origin, origin.MessageId, conversationId, admitted.Value.TurnId);
            }, CommitPolicy.OnSuccess, ct);
        }
        catch (UniqueConstraintViolationException exception) when (exception.ConstraintName is ActiveTurnKeys.AssistantActiveTurn)
        {
            return AssistantErrors.TurnInProgress;
        }
    }

    private static LinkedPersonTurn? Repeated(ExecutionActor actor, LinkedPersonQuestion question, AssistantChannelConversationRow row) =>
        row is { AdmittedTurnId: { } turn, AdmittedConversationId: { } conversation }
            ? new(actor.TenantId!.Value, actor.OwnerUserId, question.Origin, question.Origin.MessageId, conversation, turn) : null;

    private AssistantConversation Create(Attempt attempt)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var row = AssistantConversation.Create(attempt.Actor.OwnerUserId, attempt.Actor.Access, nowUtc);
        row.RecordQuick(attempt.Title, nowUtc);
        repository.Add(row);
        return row;
    }

    private static Error Translate(Error error)
    {
        if (error.Code == AssistantErrors.TurnInProgress.Code) return LinkedPersonErrors.Busy;
        if (error.Code == AssistantErrors.LimitMonthlyReachedCode) return LinkedPersonErrors.MonthlyLimit;
        if (error.Code == AssistantErrors.LimitDailyReachedCode && error.Metadata?["dailyLimit"] is int limit
            && error.Metadata["dailyResetAtUtc"] is DateTime resetAtUtc) return LinkedPersonErrors.DailyLimit(limit, resetAtUtc);
        return error == AccessErrors.Wrong || error == LinkedPersonErrors.Busy ? error : LinkedPersonErrors.Unavailable;
    }

    private static Guid ChatKey(Guid chatId) => new(SHA256.HashData(Encoding.UTF8.GetBytes($"person-channel:{chatId:N}")).AsSpan(0, 16));

    private sealed record Attempt(ExecutionActor Actor, LinkedPersonQuestion Question, AssistantChannelConversationRow Seen,
        Guid? ConversationId, AssistantTurnPreparation Prepared, DateTime SinceUtc, string Title, Func<CancellationToken, Task<bool>> IsCurrent)
    {
        public override string ToString() => nameof(Attempt);
    }
}
