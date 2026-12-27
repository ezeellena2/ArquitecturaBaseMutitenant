using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Mecánica común de atención de conversaciones de organización (<c>inbox</c> con valor) y consultas de Plataforma
/// (<c>inbox</c> nulo): tomar bajo lock, responder, dejar notas, enviar plantillas, pasar a equipo o persona/operador con
/// permiso vigente y revisar envíos «Sin confirmar». Corre dentro de la transacción abierta por el servicio de entrada; las
/// opciones de «Pasar», que solo leen, las arma <see cref="WhatsAppTransferOptionsBuilder"/>, con el mismo control que el pase
/// (<see cref="WhatsAppAttendancePolicy"/>).
/// </summary>
internal sealed class WhatsAppConversationEditor(IWhatsAppChatRepository chats, IPlatformWhatsAppChatRepository platformChats,
    WhatsAppTeamGuard teamGuard, WhatsAppConversationResponseBuilder responses, WhatsAppReplyIssuer replies,
    WhatsAppConversationMessageWriter messages, WhatsAppAttendancePolicy attendance, ICurrentUser user, TimeProvider clock)
{
    internal async Task<Result> TakeAsync(WhatsAppInbox? inbox, Guid id, CancellationToken ct)
    {
        if (await GetForTakeAsync(inbox, id, ct) is not { } chat) return Result.Failure(WhatsAppErrors.ConversationNotFound);
        var previousAssigneeId = chat.AssigneeUserId;
        var result = await TakeAsync(chat, ct);
        if (result.IsSuccess && chat.AssigneeUserId != previousAssigneeId) await messages.NoticeAsync(chat, ct);
        return result;
    }

    internal async Task<Result<WhatsAppChatMessageResponse>> SendAsync(WhatsAppInbox? inbox, Guid id, SendWhatsAppMessageRequest request,
        CancellationToken ct)
    {
        var text = request.Text!.Trim();
        if (await GetForTakeAsync(inbox, id, ct) is not { } chat) return WhatsAppErrors.ConversationNotFound;
        var taken = await TakeAsync(chat, ct);
        if (taken.IsFailure) return taken.Error;
        var issued = await replies.IssueAsync(chat, text, ct);
        if (issued.IsFailure) return issued.Error;
        var message = await AddOutboundAsync(chat, WhatsAppChatMessageKind.Text, text, issued.Value, null, ct);
        return WhatsAppConversationResponseBuilder.Response(message);
    }

    internal async Task<Result<WhatsAppChatMessageBase>> SendFileAsync(WhatsAppInbox? inbox, Guid id, WhatsAppOutboundFile file,
        CancellationToken ct)
    {
        if (await GetForTakeAsync(inbox, id, ct) is not { } chat) return WhatsAppErrors.ConversationNotFound;
        var taken = await TakeAsync(chat, ct);
        if (taken.IsFailure) return taken.Error;
        var issued = await replies.IssueFileAsync(chat, file, ct);
        if (issued.IsFailure) return issued.Error;
        return await messages.AddOutboundMediaAsync(chat, Me, await MyNameAsync(ct), file.Caption, file.Kind, issued.Value,
            clock.GetUtcNow().UtcDateTime, ct);
    }

    internal async Task<Result<WhatsAppChatMessageResponse>> AddNoteAsync(WhatsAppInbox? inbox, Guid id, AddWhatsAppNoteRequest request,
        CancellationToken ct)
    {
        if (await GetForUpdateAsync(inbox, id, null, ct) is not { } chat) return WhatsAppErrors.ConversationNotFound;
        var note = await messages.AddNoteAsync(chat, Me, await MyNameAsync(ct), request.Text!.Trim(),
            clock.GetUtcNow().UtcDateTime, ct);
        return WhatsAppConversationResponseBuilder.Response(note);
    }

    internal async Task<Result> TransferAsync(WhatsAppInbox? inbox, Guid id, TransferWhatsAppConversationRequest request, CancellationToken ct)
    {
        // La persona elegida se bloquea antes que la conversación, con el mismo lock que toma lo que le saca el permiso o el
        // acceso (B12): si ese cambio está en curso, esto lo espera y después decide con lo que quedó.
        Guid? assigneeUserId = null;
        if (inbox is not null)
        {
            // En la organización se ubica sin tracking para saber qué cuenta bloquear, y se relee después del lock: una baja
            // que terminó mientras esperaba la deja afuera.
            var member = request.MemberId is { } memberId
                ? (await teamGuard.ListActiveMembersAsync([memberId], ct)).SingleOrDefault() : null;
            if (member is not null)
            {
                await chats.LockAssigneesAsync([member.UserId], ct);
                if ((await teamGuard.ListActiveMembersAsync([member.MemberId], ct)).Count == 1)
                    assigneeUserId = member.UserId;
            }
        }
        else if (request.MemberId is { } accountId)
        {
            // En Plataforma la persona es una cuenta de operador, y el lock es el global que toma todo cambio de sus permisos.
            await platformChats.LockOperatorsAsync(ct);
            assigneeUserId = accountId;
        }
        if (request.TeamId is { } requestedTeamId) await teamGuard.LockAsync(inbox, requestedTeamId, ct);

        if (await GetForUpdateAsync(inbox, id, request.Version, ct) is not { } chat)
            return Result.Failure(WhatsAppErrors.ConversationNotFound);
        // Solo quien sigue activa, con la cuenta activa, y puede atender esta bandeja, leído después del lock (KAN-86).
        if (request.MemberId is not null && (assigneeUserId is not { } userId || !await attendance.CanAttendAsync(userId, inbox, ct)))
            return Result.Failure(FieldErrors.Validation("memberId", WhatsAppTexts.Get("WhatsApp.Validation.SelectionInvalid")));
        // Un equipo de la otra bandeja, o de la organización en Plataforma, no existe para esta conversación.
        if (request.TeamId is { } teamId && !await teamGuard.ExistsInScopeAsync(inbox, teamId, ct))
            return Result.Failure(WhatsAppErrors.TeamNotFound);
        var previousTeamId = chat.TeamId;
        var previousWaitingSinceUtc = chat.WaitingSinceUtc;
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (chat is WhatsAppChat organization)
        {
            var wasAssistant = organization.AttentionMode == WhatsAppAttentionMode.Assistant;
            if (organization.TransferToManualAttention(request.TeamId, assigneeUserId, Me, nowUtc) is { } change)
                chats.Add(change);
            if (wasAssistant && previousTeamId == organization.TeamId)
                previousWaitingSinceUtc = null;
        }
        else
        {
            chat.Transfer(request.TeamId, assigneeUserId, nowUtc);
        }
        await teamGuard.ScheduleWaitingNoticeAsync(inbox is null, chat, previousTeamId, previousWaitingSinceUtc, ct);
        await messages.NoticeAsync(chat, ct);
        return Result.Success();
    }

    internal async Task<Result<WhatsAppChatMessageResponse>> SendTemplateAsync(WhatsAppInbox? inbox, Guid id,
        SendWhatsAppTemplateRequest request, CancellationToken ct)
    {
        var variables = request.Variables?.Select(value => value.Trim()).ToList() ?? [];
        if (await GetForTakeAsync(inbox, id, ct) is not { } chat) return WhatsAppErrors.ConversationNotFound;
        var taken = await TakeAsync(chat, ct);
        if (taken.IsFailure) return taken.Error;
        var issued = await replies.IssueTemplateAsync(chat, inbox is null, request.TemplateId!.Value, variables, ct);
        if (issued.IsFailure) return issued.Error;
        var message = await AddOutboundAsync(chat, WhatsAppChatMessageKind.Template, issued.Value.Text,
            issued.Value.OutboxMessageId, issued.Value.TemplateId, ct);
        return WhatsAppConversationResponseBuilder.Response(message);
    }

    internal async Task<Result> ReviewAsync(WhatsAppInbox? inbox, Guid id, Guid messageId, CancellationToken ct)
    {
        if (await GetForUpdateAsync(inbox, id, null, ct) is not { } chat || await GetMessageAsync(inbox, id, messageId, ct) is not { } message)
            return Result.Failure(WhatsAppErrors.ConversationNotFound);
        if (message.ReviewedAtUtc is not null) return Result.Success();
        if ((await responses.MessageAsync(inbox, id, messageId, ct))?.Status != WhatsAppChatMessageStatus.Uncertain)
            return Result.Failure(WhatsAppErrors.MessageNotUncertain);
        await messages.MarkReviewedAsync(chat, message, Me, await MyNameAsync(ct), clock.GetUtcNow().UtcDateTime, ct);
        return Result.Success();
    }

    private Guid Me => user.UserId ?? throw new InvalidOperationException("An authenticated user is required.");

    private Task<string?> MyNameAsync(CancellationToken ct) => responses.NameAsync(Me, ct);

    /// <summary>Lo toma quien escribe; si ya es de otra persona, TakenByOther con su nombre y nada sale.</summary>
    private async Task<Result> TakeAsync(WhatsAppChatBase chat, CancellationToken ct)
    {
        if ((await messages.TakeAsync(chat, Me, clock.GetUtcNow().UtcDateTime, ct)).IsSuccess) return Result.Success();
        var taker = chat.AssigneeUserId!.Value;
        return Result.Failure(WhatsAppErrors.ConversationTakenByOther(await responses.NameAsync(taker, ct) ?? string.Empty));
    }

    private async Task<WhatsAppChatMessageBase> AddOutboundAsync(WhatsAppChatBase chat, WhatsAppChatMessageKind kind,
        string text, Guid outboxMessageId, Guid? templateId, CancellationToken ct) =>
        await messages.AddOutboundAsync(chat, kind, Me, await MyNameAsync(ct), text, outboxMessageId, templateId,
            clock.GetUtcNow().UtcDateTime, ct);

    /// <summary>
    /// La conversación con su lock para tomarla (responder o mandar una plantilla también la toman). Antes, el lock de quien la
    /// toma, el mismo que toman «Transferir», la pérdida de acceso y el suelte de una cuenta suspendida (KAN-82), y en el mismo
    /// orden (la persona, después la conversación): en la organización, el de esa persona; en Plataforma, el global de los
    /// operadores. Bajo ese lock vuelve a mirar, con lo confirmado, si todavía puede atender la bandeja (cuenta activa y
    /// permiso): un pedido que pasó la autorización antes de una suspensión o de perder el permiso no se queda con el chat
    /// que se acaba de soltar. Para quien ya no puede atenderla, la conversación no existe (404, como el resto de la bandeja).
    /// </summary>
    private async Task<WhatsAppChatBase?> GetForTakeAsync(WhatsAppInbox? inbox, Guid id, CancellationToken ct)
    {
        if (inbox is not null) await chats.LockAssigneesAsync([Me], ct);
        else await platformChats.LockOperatorsAsync(ct);
        if (!await attendance.CanAttendAsync(Me, inbox, ct)) return null;
        return await GetForUpdateAsync(inbox, id, null, ct);
    }

    private async Task<WhatsAppChatBase?> GetForUpdateAsync(WhatsAppInbox? inbox, Guid id, uint? expectedVersion, CancellationToken ct) =>
        inbox is { } box
            ? await chats.GetForUpdateAsync(id, box, expectedVersion, ct)
            : await platformChats.GetForUpdateAsync(id, expectedVersion, ct);

    private async Task<WhatsAppChatMessageBase?> GetMessageAsync(WhatsAppInbox? inbox, Guid id, Guid messageId, CancellationToken ct) =>
        inbox is not null
            ? await chats.GetMessageAsync(id, messageId, ct)
            : await platformChats.GetMessageAsync(id, messageId, ct);
}
