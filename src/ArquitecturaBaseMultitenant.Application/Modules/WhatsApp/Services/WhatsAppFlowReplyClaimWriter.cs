using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Intervalos de reintento de captura y devolución a otra copia para respuestas de Flow (E14, §6.7 y §16).</summary>
internal static class WhatsAppFlowReplySchedule
{
    private static readonly int[] RetrySeconds = [30, 90, 210, 450, 930];
    private static readonly TimeSpan FileRetryWindow = TimeSpan.FromDays(1);
    private static readonly IReadOnlyList<TimeSpan> FileDelays = QueuedMessageDefinition.DoublingDelays(
        TimeSpan.FromSeconds(30), TimeSpan.FromHours(1), FileRetryWindow);

    public const int MinRetriesBeforeReject = 5;

    public static readonly TimeSpan MinTechnicalWindow = TimeSpan.FromMinutes(15);

    public static readonly TimeSpan UnknownProfileWindow = TimeSpan.FromDays(1);

    public static TimeSpan NextDelay(int attempts)
    {
        var index = Math.Clamp(attempts - 1, 0, RetrySeconds.Length - 1);
        return TimeSpan.FromSeconds(RetrySeconds[index]);
    }

    public static TimeSpan? NextFileDelay(int attempts, TimeSpan age)
    {
        if (attempts >= MinRetriesBeforeReject && age >= FileRetryWindow) return null;
        var delay = FileDelays[Math.Clamp(attempts - 1, 0, FileDelays.Count - 1)];
        var remaining = FileRetryWindow - age;
        return attempts >= MinRetriesBeforeReject && remaining < delay ? remaining : delay;
    }
}

/// <summary>
/// Ejecuta dentro de la UoW de <see cref="WhatsAppFlowReplyService.ClaimAsync"/> el bloqueo de la entrada, la búsqueda de la sesión por
/// <c>TokenHash</c>, la inserción idempotente del mensaje entrante <c>Form</c> en la conversación, el control de vencimiento con la hora
/// firmada de Meta y la verificación estructural contra el <c>FieldMap</c> y <c>ProtectedOffer</c> (E14, §6.7, §6b.3 y ADR 0060).
/// </summary>
internal sealed class WhatsAppFlowReplyClaimWriter(
    WhatsAppInboundGuard guard,
    IWhatsAppFlowSessionRepository sessions,
    IWhatsAppFlowBindingReader bindings,
    IWhatsAppChatRepository chats,
    IWhatsAppCustomerRepository customers,
    IActiveMemberPhoneReader members,
    IPayloadProtector protector,
    ISecureTokenGenerator tokens,
    TimeProvider clock)
{
    public async Task<Result<WhatsAppFlowReplyClaimResult>> WriteClaimAsync(
        WhatsAppInboundClaim claim,
        Guid organizationId,
        WhatsAppLiveNoticeIssuer liveNotices,
        WhatsAppInboundRetryWriter inbound,
        WhatsAppFlowReplyCompletionWriter completion,
        CancellationToken ct)
    {
        var context = await guard.LockAsync(claim, ct);
        if (context is null)
        {
            return WhatsAppFlowReplyClaimResult.NoOp;
        }

        var message = context.Message;
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (context.Channel is not { OrganizationId: { } channelOrgId } channel
            || channelOrgId != organizationId
            || context.Contact is not { } contact
            || message.ProtectedFlowResponse is null)
        {
            if (await FindReceivingSessionAsync(message, ct) is not null) return ReplyUnavailable;
            return CompleteMessageOrExpire(message, claim.LeaseId, nowUtc);
        }

        // Si el anillo no la abre, la respuesta entra al chat como no reconocida, una sola vez, en lugar de reintentarse y perderse.
        var rawJson = protector.TryUnprotect(message.ProtectedFlowResponse, organizationId) ?? string.Empty;
        var waId = PhoneNumber.Create(contact.WaId).Value;
        await chats.LockAsync(channel.Id, waId.Value, ct);

        var (session, sessionChat) = await FindMatchingSessionAsync(rawJson, channel.Id, waId, ct);
        var clampedOccurredAtUtc = message.OccurredAtUtc > nowUtc ? nowUtc : message.OccurredAtUtc;
        var existingChatMessage = await chats.GetByWamidAsync(message.Wamid, ct);
        if (session is null && await FindReceivingSessionAsync(existingChatMessage, ct) is not null)
            return ReplyUnavailable;

        if (session is not null
            && existingChatMessage is not null
            && session.ResponseMessageId == existingChatMessage.Id
            && session.State is not (WhatsAppFlowSessionState.Pending or WhatsAppFlowSessionState.Receiving))
        {
            message.ClearProfileName();
            return CompleteMessageOrExpire(message, claim.LeaseId, nowUtc);
        }

        // Sin sesión vigente o cuando llega un segundo nfm_reply con otro wamid sobre una sesión ya consumida: entra como no reconocido.
        if (session is null || !CanAttach(session, existingChatMessage))
        {
            await WriteUnrecognizedReplyAsync(channel, waId, message, existingChatMessage, clampedOccurredAtUtc, nowUtc, liveNotices, ct);
            return CompleteMessageOrExpire(message, claim.LeaseId, nowUtc);
        }

        var alreadyAttached = existingChatMessage is not null && existingChatMessage.FlowSessionId == session.Id
            && session.ResponseMessageId == existingChatMessage.Id;
        var (chatMessage, effectiveOccurredAtUtc) = await AttachReplyAsync(session, sessionChat!, existingChatMessage,
            waId, message, clampedOccurredAtUtc, nowUtc, liveNotices, ct);
        var reply = new AttachedReply(claim, organizationId, channel, message, session, chatMessage, effectiveOccurredAtUtc, nowUtc);
        if (session.Inbox == WhatsAppInbox.Internal)
            return await VerifyInternalAsync(reply, rawJson, context.OriginalMethodOwned, alreadyAttached, inbound, completion, ct);
        return await VerifyReplyAsync(reply, rawJson, inbound, ct);
    }

    private async Task<Result<WhatsAppFlowReplyClaimResult>> VerifyInternalAsync(
        AttachedReply reply, string rawJson, bool owned, bool alreadyAttached, WhatsAppInboundRetryWriter inbound,
        WhatsAppFlowReplyCompletionWriter completion, CancellationToken ct)
    {
        var (claim, _, _, message, session, chatMessage, _, nowUtc) = reply;
        if (message.OriginalUserId is null || message.OriginalUserId != session.RecipientUserId
            || message.OriginalMethodId is null || (!owned && !alreadyAttached))
        {
            session.Reject(chatMessage.Id, StructuredAnswerRules.InvalidResponseCode);
            return CompleteMessageOrExpire(message, claim.LeaseId, nowUtc);
        }

        var verified = await VerifyReplyAsync(reply, rawJson, inbound, ct);
        if (owned || verified.IsFailure || verified.Value.PendingCapture is not { } pending) return verified;

        // Forms pudo confirmar antes de que se interrumpiera el cierre del mismo wamid. Sin titularidad
        // solo se concilia ese comprobante dentro de este reclamo. Nunca se devuelve trabajo de captura.
        var recovered = await completion.RecoverAsync(pending, session, ct);
        if (recovered.IsFailure) return recovered.Error;
        return CompleteMessageOrExpire(message, claim.LeaseId, clock.GetUtcNow().UtcDateTime);
    }

    private static bool CanAttach(WhatsAppFlowSession session, WhatsAppChatMessage? existing) =>
        session.LocationState != WhatsAppFlowLocationState.Requested
        && session.State is WhatsAppFlowSessionState.Pending or WhatsAppFlowSessionState.Receiving
        && (existing is null || existing.ChatId == session.ConversationId)
        && (session.State != WhatsAppFlowSessionState.Receiving || session.ResponseMessageId == existing?.Id)
        && (session.ResponseMessageId is null || session.ResponseMessageId == existing?.Id);

    private async Task<(WhatsAppFlowSession? Session, WhatsAppChat? Chat)> FindMatchingSessionAsync(
        string rawJson, Guid channelId, PhoneNumber waId, CancellationToken ct)
    {
        if (!WhatsAppFlowReplyVerifier.TryExtractFlowToken(rawJson, out var flowToken, out _)) return (null, null);
        var session = await sessions.GetByTokenHashForUpdateAsync(tokens.Hash(flowToken!), ct);
        if (session is null) return (null, null);
        var chat = await chats.GetByIdForUpdateAsync(session.ConversationId, ct);
        if (chat is null || chat.ChannelId != channelId || !string.Equals(chat.WaId, waId.Value, StringComparison.Ordinal))
            return (null, null);
        return (session, chat);
    }

    private async Task<(WhatsAppChatMessage Message, DateTime OccurredAtUtc)> AttachReplyAsync(
        WhatsAppFlowSession session, WhatsAppChat sessionChat, WhatsAppChatMessage? existingChatMessage,
        PhoneNumber waId, WhatsAppMessage message, DateTime clampedOccurredAtUtc, DateTime nowUtc,
        WhatsAppLiveNoticeIssuer liveNotices, CancellationToken ct)
    {
        var effectiveOccurredAtUtc = AlignReplyTimestamp(clampedOccurredAtUtc, session.SentAtUtc, sessionChat.LastMessageAtUtc);

        if (session.Inbox == WhatsAppInbox.Customers)
        {
            var customer = await EnsureCustomerAsync(waId, nowUtc, ct);
            customer.TakeProfileName(ProfileName(message), nowUtc);

            customer.RecordConversation(effectiveOccurredAtUtc);
        }

        message.ClearProfileName();

        var chatMessage = existingChatMessage;
        if (chatMessage is null)
        {
            chatMessage = WhatsAppChatMessage.InboundForm(sessionChat.Id, message.Wamid, session.Id, effectiveOccurredAtUtc);
            chats.Add(chatMessage);
            sessionChat.RecordInboundForm(effectiveOccurredAtUtc, chatMessage.Id);
        }

        session.AttachResponse(chatMessage.Id);
        await liveNotices.OrganizationAsync([sessionChat.Id], ct);

        return (chatMessage, effectiveOccurredAtUtc);
    }

    private sealed record AttachedReply(
        WhatsAppInboundClaim Claim, Guid OrganizationId, WhatsAppInboundChannel Channel, WhatsAppMessage Message,
        WhatsAppFlowSession Session, WhatsAppChatMessage ChatMessage, DateTime EffectiveOccurredAtUtc, DateTime NowUtc);

    private async Task<Result<WhatsAppFlowReplyClaimResult>> VerifyReplyAsync(
        AttachedReply reply, string rawJson, WhatsAppInboundRetryWriter inbound, CancellationToken ct)
    {
        var (claim, organizationId, _, message, session, chatMessage, _, nowUtc) = reply;
        // El vencimiento siempre compara la hora firmada por Meta contra ExpiresAtUtc (§6.7 y §14).
        if (message.OccurredAtUtc > session.ExpiresAtUtc)
        {
            session.MarkExpired(chatMessage.Id, WhatsAppErrors.FlowSessionExpiredCode);
            return CompleteMessageOrExpire(message, claim.LeaseId, nowUtc);
        }

        var binding = await bindings.FindByIdAsync(session.BindingId, ct);
        if (binding is null)
        {
            session.Reject(chatMessage.Id, StructuredAnswerRules.InvalidResponseCode);
            return CompleteMessageOrExpire(message, claim.LeaseId, nowUtc);
        }

        string? offerJson = null;
        if (session.ProtectedOffer is not null)
        {
            // Sin la oferta que se mandó no se puede comprobar la respuesta: se rechaza por no coincidir, no como si la rechazara Meta.
            offerJson = protector.TryUnprotect(session.ProtectedOffer, organizationId);
            if (offerJson is null)
            {
                session.Reject(chatMessage.Id, StructuredAnswerRules.InvalidResponseCode);
                return CompleteMessageOrExpire(message, claim.LeaseId, nowUtc);
            }
        }

        var verification = WhatsAppFlowReplyVerifier.Verify(
            rawJson,
            binding.Profile,
            binding.FieldMap,
            session.Culture,
            offerJson,
            session.SourceAttachmentFieldId);

        if (verification.Outcome == WhatsAppFlowReplyVerifyOutcome.UnknownProfile)
        {
            // ADR 0060 y §6.7: un perfil desconocido queda en la cola para otra copia hasta 5 fallas y 1 día cumplido.
            if (message.Attempts >= WhatsAppFlowReplySchedule.MinRetriesBeforeReject
                && (nowUtc - message.ReceivedAtUtc) >= WhatsAppFlowReplySchedule.UnknownProfileWindow)
            {
                session.Reject(chatMessage.Id, WhatsAppErrors.FlowUnsupportedConfigurationCode);
                return CompleteMessageOrExpire(message, claim.LeaseId, nowUtc);
            }

            var delay = WhatsAppFlowReplySchedule.NextDelay(message.Attempts);
            return await inbound.RescheduleFlowAsync(message, claim.LeaseId, nowUtc, delay, WhatsAppMessageStatus.Pending, ct)
                ? WhatsAppFlowReplyClaimResult.Deferred()
                : WhatsAppErrors.LeaseExpired;
        }

        if (verification.Outcome == WhatsAppFlowReplyVerifyOutcome.Rejected)
        {
            session.Reject(chatMessage.Id, verification.ErrorCode!, verification.ErrorFieldLabel);
            return CompleteMessageOrExpire(message, claim.LeaseId, nowUtc);
        }

        return PrepareCapture(reply, verification);
    }

    private Result<WhatsAppFlowReplyClaimResult> PrepareCapture(AttachedReply reply, WhatsAppFlowReplyVerification verification)
    {
        var (claim, organizationId, channel, message, session, chatMessage, effectiveOccurredAtUtc, nowUtc) = reply;
        var capturedValues = verification.Values!;
        if (session.LocationState == WhatsAppFlowLocationState.Received)
        {
            var point = session.ProtectedLocation is { } protectedPoint
                ? WhatsAppFlowLocationPayload.Read<WhatsAppCapturedLocation>(protector.TryUnprotect(protectedPoint, organizationId)) : null;
            if (point is null)
            {
                session.Reject(chatMessage.Id, StructuredAnswerRules.InvalidResponseCode);
                return CompleteMessageOrExpire(message, claim.LeaseId, nowUtc);
            }
            capturedValues = [.. capturedValues, new(point.FieldId, Location: point.Point)];
        }

        var capture = BuildCapture(session, capturedValues, verification, message);

        var pending = new WhatsAppPendingFlowCapture(
            claim,
            organizationId,
            session.Id,
            session.ConversationId,
            chatMessage.Id,
            effectiveOccurredAtUtc,
            message.OriginalUserId,
            capture);

        if (verification.Files is { Count: > 0 } files)
        {
            var isResume = session.State == WhatsAppFlowSessionState.Receiving;
            session.BeginReceiving(chatMessage.Id, files.Count);
            pending = pending with
            {
                Files = new WhatsAppPendingFlowFiles(channel.Id, channel.PhoneNumberId, message.LeaseUntilUtc!.Value,
                    verification.MaxFileBytes!.Value, files, isResume),
            };
        }

        return WhatsAppFlowReplyClaimResult.ReadyToCapture(pending);
    }

    private static StructuredRecordCapture BuildCapture(WhatsAppFlowSession session, IReadOnlyList<StructuredCapturedValue> capturedValues,
        WhatsAppFlowReplyVerification verification, WhatsAppMessage message)
    {
        var respondent = session.Inbox == WhatsAppInbox.Internal
            ? StructuredRecipient.Member(session.RecipientUserId ?? Guid.Empty)
            : StructuredRecipient.Contact(session.RecipientContactId ?? Guid.Empty);
        return new StructuredRecordCapture(
            session.SourceRef is { } documentId ? StructuredRecordCapture.DocumentSourceKey(documentId) : $"whatsapp:{session.Id:D}",
            Guid.Empty,
            session.VersionId,
            respondent,
            message.OccurredAtUtc,
            capturedValues,
            session.Culture)
        {
            RespondentPhoneMethodId = session.Inbox == WhatsAppInbox.Internal ? message.OriginalMethodId : null,
            Rows = verification.Rows,
            SuggestedByRecordId = session.SuggestedByRecordId,
            SourceDocumentId = session.SourceRef,
            SourceConversationId = session.SourceRef is null ? null : session.ConversationId,
            SourceAttachmentFieldId = session.SourceAttachmentFieldId,
            InvalidFieldIds = verification.InvalidFieldIds,
            LocationAccountId = session.LocationAccountId,
        };
    }

    public async Task<WhatsAppFlowSession?> FindReceivingSessionAsync(WhatsAppMessage message, CancellationToken ct) =>
        await FindReceivingSessionAsync(await chats.GetByWamidAsync(message.Wamid, ct), ct);

    private async Task<WhatsAppFlowSession?> FindReceivingSessionAsync(WhatsAppChatMessage? chatMessage, CancellationToken ct)
    {
        if (chatMessage?.FlowSessionId is not { } sessionId) return null;
        var session = await sessions.GetForUpdateAsync(sessionId, ct);
        return session is { State: WhatsAppFlowSessionState.Receiving } && session.ResponseMessageId == chatMessage.Id
            && session.ConversationId == chatMessage.ChatId ? session : null;
    }

    private static readonly Error ReplyUnavailable = Error.ServiceUnavailable(
        StructuredAnswerRules.FileDownloadFailedCode, "The file response could not be read.");

    public async Task<Guid?> RejectExhaustedSessionAsync(
        WhatsAppMessage message,
        Guid organizationId,
        DateTime nowUtc,
        CancellationToken ct)
    {
        var existingChatMessage = await chats.GetByWamidAsync(message.Wamid, ct);
        if (existingChatMessage is not null)
        {
            var bound = await sessions.GetByResponseMessageForUpdateAsync(existingChatMessage.Id, ct);
            if (bound is { State: WhatsAppFlowSessionState.Pending })
            {
                bound.Reject(existingChatMessage.Id, WhatsAppErrors.FlowProviderRejectedCode);
                return existingChatMessage.ChatId;
            }

            return null;
        }

        if (message.ProtectedFlowResponse is null) return null;

        var rawJson = protector.TryUnprotect(message.ProtectedFlowResponse, organizationId);
        if (!WhatsAppFlowReplyVerifier.TryExtractFlowToken(rawJson, out var flowToken, out _))
        {
            return null;
        }

        var session = await sessions.GetByTokenHashForUpdateAsync(tokens.Hash(flowToken!), ct);
        if (session is not { State: WhatsAppFlowSessionState.Pending, ResponseMessageId: null })
        {
            return null;
        }

        var chat = await chats.GetByIdForUpdateAsync(session.ConversationId, ct);
        if (chat is null) return null;

        var clampedOccurredAtUtc = message.OccurredAtUtc > nowUtc ? nowUtc : message.OccurredAtUtc;
        var effectiveOccurredAtUtc = AlignReplyTimestamp(clampedOccurredAtUtc, session.SentAtUtc, chat.LastMessageAtUtc);
        var chatMessage = WhatsAppChatMessage.InboundForm(chat.Id, message.Wamid, session.Id, effectiveOccurredAtUtc);
        chats.Add(chatMessage);
        chat.RecordInboundForm(effectiveOccurredAtUtc, chatMessage.Id);
        session.Reject(chatMessage.Id, WhatsAppErrors.FlowProviderRejectedCode);
        return chat.Id;
    }

    private async Task WriteUnrecognizedReplyAsync(
        WhatsAppInboundChannel channel,
        PhoneNumber waId,
        WhatsAppMessage message,
        WhatsAppChatMessage? existingChatMessage,
        DateTime occurredAtUtc,
        DateTime nowUtc,
        WhatsAppLiveNoticeIssuer liveNotices,
        CancellationToken ct)
    {
        var memberUserId = await members.FindMemberUserIdAsync(waId, ct);
        var inbox = memberUserId is null ? WhatsAppInbox.Customers : WhatsAppInbox.Internal;
        var customer = memberUserId is null ? await EnsureCustomerAsync(waId, nowUtc, ct) : null;

        customer?.TakeProfileName(ProfileName(message), nowUtc);

        message.ClearProfileName();

        var chat = await chats.GetAsync(channel.Id, waId.Value, inbox, ct);
        if (chat is null)
        {
            chat = customer is null
                ? WhatsAppChat.ForMember(channel.Id, waId, memberUserId!.Value, nowUtc)
                : WhatsAppChat.ForCustomer(channel.Id, waId, customer.Id, nowUtc);
            chats.Add(chat);
        }

        var effectiveOccurredAtUtc = AlignSameSecond(occurredAtUtc, chat.LastMessageAtUtc);
        customer?.RecordConversation(effectiveOccurredAtUtc);
        if (existingChatMessage is null)
        {
            var unrecognized = WhatsAppChatMessage.InboundForm(chat.Id, message.Wamid, flowSessionId: null, effectiveOccurredAtUtc);
            chats.Add(unrecognized);
            chat.RecordInboundForm(effectiveOccurredAtUtc, unrecognized.Id);
            liveNotices.Inbound(chat, channel);
        }
    }

    /// <summary>
    /// El nombre del perfil que llegó con la respuesta. El que el anillo ya no abre se toma como ausente (ADR 0065 §6): si no, la
    /// transacción caería en cada reintento y, al agotarlos, la respuesta se perdería sin dejar nada en el chat.
    /// </summary>
    private string? ProfileName(WhatsAppMessage message) =>
        message.EncryptedProfileName is { } encryptedProfile ? protector.TryUnprotect(encryptedProfile) : null;

    /// <summary>
    /// Meta entrega <c>timestamp</c> truncado a segundos enteros: una respuesta a una sesión no puede quedar fechada antes de su envío ni,
    /// dentro del mismo segundo entero, detrás del último mensaje ya asentado en el chat.
    /// </summary>
    private static DateTime AlignReplyTimestamp(DateTime occurredAtUtc, DateTime sessionSentAtUtc, DateTime chatLastMessageAtUtc)
    {
        var aligned = occurredAtUtc < sessionSentAtUtc ? sessionSentAtUtc : occurredAtUtc;
        return AlignSameSecond(aligned, chatLastMessageAtUtc);
    }

    private static DateTime AlignSameSecond(DateTime occurredAtUtc, DateTime chatLastMessageAtUtc) =>
        occurredAtUtc < chatLastMessageAtUtc && (chatLastMessageAtUtc - occurredAtUtc) < TimeSpan.FromSeconds(1)
            ? chatLastMessageAtUtc
            : occurredAtUtc;

    private async Task<WhatsAppCustomer> EnsureCustomerAsync(PhoneNumber waId, DateTime nowUtc, CancellationToken ct)
    {
        if (await customers.GetByWaIdForUpdateAsync(waId.Value, ct) is { } existing) return existing;
        await customers.LockAsync(ct);
        if (await customers.GetByWaIdForUpdateAsync(waId.Value, ct) is { } concurrent) return concurrent;
        var created = WhatsAppCustomer.Create(waId, nowUtc);
        customers.Add(created);
        return created;
    }

    private static Result<WhatsAppFlowReplyClaimResult> CompleteMessageOrExpire(
        WhatsAppMessage message,
        Guid leaseId,
        DateTime nowUtc) =>
        message.Complete(leaseId, nowUtc)
            ? WhatsAppFlowReplyClaimResult.Immediate()
            : WhatsAppErrors.LeaseExpired;
}
