using System.Runtime.CompilerServices;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.ReferenceData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Rehace los envíos abiertos con archivos del chat que Meta identificó en un 131052.</summary>
internal sealed class WhatsAppFlowReplyLossService(
    WhatsAppFlowLossReceiptResolver receipts,
    IWhatsAppFlowSessionRepository sessions,
    IWhatsAppChatRepository chats,
    IStructuredFormSource forms,
    IWhatsAppFlowBindingReader bindings,
    WhatsAppFormIssuer issuer,
    ICultureCatalog cultures,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<WhatsAppFlowReplyLossService> logger) : IWhatsAppFlowReplyLossService
{
    private const int BatchSize = 1_000;

    public Task<Result> ConsumeAsync(ResendLostFlowReply message, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "ResendLostFlowReply", () =>
            unitOfWork.ExecuteInTransactionAsync(token => ResendInsideTransactionAsync(message, token), CommitPolicy.OnSuccess, ct));

    private async Task<Result> ResendInsideTransactionAsync(ResendLostFlowReply message, CancellationToken ct)
    {
        if (await receipts.FindAsync(message, ct) is not { } receipt) return Result.Success();

        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var first = await sessions.ListResendCandidatesAsync(receipt.ChannelId, receipt.WaId, receipt.OccurredAtUtc,
            nowUtc, after: null, BatchSize, ct);
        if (first.Count == 0) return Result.Success();

        // El lock de los responsables precede al del chat; la captura de respuesta toma chat antes de sesión.
        // El repositorio toma todos los locks de responsables juntos para ordenar sus claves globalmente.
        var senders = new HashSet<Guid>();
        await foreach (var batch in CandidateBatchesAsync(receipt, nowUtc, first, ct))
            senders.UnionWith(batch.Select(candidate => candidate.SenderUserId));
        await chats.LockAssigneesAsync(senders, ct);
        await chats.LockAsync(receipt.ChannelId, receipt.WaId, ct);
        var lockedChats = new Dictionary<Guid, WhatsAppChat?>();
        await foreach (var batch in CandidateBatchesAsync(receipt, nowUtc, first, ct))
            foreach (var candidate in batch)
                if (senders.Contains(candidate.SenderUserId))
                    await TryResendAsync(receipt, candidate, lockedChats, ct);

        return Result.Success();
    }

    private async IAsyncEnumerable<IReadOnlyList<WhatsAppFlowResendCandidate>> CandidateBatchesAsync(WhatsAppLostFlowReply receipt,
        DateTime nowUtc, IReadOnlyList<WhatsAppFlowResendCandidate> first, [EnumeratorCancellation] CancellationToken ct)
    {
        var batch = first;
        while (batch.Count > 0)
        {
            yield return batch;
            if (batch.Count < BatchSize) yield break;

            var last = batch[^1];
            batch = await sessions.ListResendCandidatesAsync(receipt.ChannelId, receipt.WaId, receipt.OccurredAtUtc, nowUtc,
                (last.SentAtUtc, last.SessionId), BatchSize, ct);
        }
    }

    private async Task TryResendAsync(WhatsAppLostFlowReply receipt, WhatsAppFlowResendCandidate candidate,
        Dictionary<Guid, WhatsAppChat?> lockedChats, CancellationToken ct)
    {
        var session = await sessions.GetForUpdateAsync(candidate.SessionId, ct);
        if (session is not { State: WhatsAppFlowSessionState.Pending, ResponseMessageId: null, ReplacedBySessionId: null }
            || session.SentAtUtc >= receipt.OccurredAtUtc || session.ExpiresAtUtc <= clock.GetUtcNow().UtcDateTime
            || session.SentByUserId != candidate.SenderUserId || session.ConversationId != candidate.ConversationId)
            return;

        if (!lockedChats.TryGetValue(candidate.ConversationId, out var chat))
        {
            chat = await chats.GetForUpdateAsync(candidate.ConversationId, session.Inbox, null, ct);
            lockedChats.Add(candidate.ConversationId, chat);
        }
        if (chat is null || chat.ChannelId != receipt.ChannelId || !string.Equals(chat.WaId, receipt.WaId, StringComparison.Ordinal))
            return;

        var verified = await issuer.VerifyResendAsync(chat, candidate.SenderUserId, ct);
        if (verified.IsFailure || verified.Value.Recipient.UserId != session.RecipientUserId
            || verified.Value.Recipient.ContactId != session.RecipientContactId)
            return;

        var sendable = await forms.FindSendableByVersionAsync(verified.Value.Recipient, session.VersionId, ct);
        if (sendable is null || sendable.Problems.Count != 0
            || !sendable.Version.Questions.Any(question => StructuredAnswerRules.IsFileType(question.Type)))
            return;

        var binding = await bindings.FindPublishedAsync(session.VersionId, verified.Value.Channel.WabaId, ct);
        if (binding is null || binding.Id != session.BindingId) return;

        var culture = await new CultureProfiles(cultures).LoadAsync(session.Culture, ct);
        var body = WhatsAppTexts.Format("Flow.ResendMessage", culture, session.FormName);
        await issuer.ResendAsync(chat, session, candidate.SenderUserId, sendable, binding, verified.Value, body, ct);
    }
}
