using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Completa el último envío todavía abierto. Se llama con la conversación bloqueada y dentro de la entrada durable.</summary>
internal sealed class WhatsAppChatPrefillWriter(IWhatsAppFlowSessionRepository sessions, IWhatsAppFlowBindingReader bindings,
    IStructuredFormSource forms, IEnumerable<IStructuredDocumentOfferSource> documents, IWhatsAppAssistantActionRepository actions,
    WhatsAppFormIssuer issuer, IPayloadProtector protector, IUserStatusReader users)
{
    internal async Task<WhatsAppChatMessage?> RecordContactAsync(WhatsAppInboundContext context, WhatsAppChat chat, Guid organizationId,
        DateTime occurredAtUtc, DateTime nowUtc, CancellationToken ct, bool allowChatPrefill = true)
    {
        var source = context.Message;
        if (source.ContentType != WhatsAppMessage.ContactContentType || source.EncryptedText is not { } ciphertext
            || WhatsAppSharedContact.Read(protector.TryUnprotect(ciphertext, organizationId)) is not { } card)
            return null;
        if (source.OriginalUserId is { } accountId && (!context.OriginalMethodOwned
            || !await CanRetainAsync(accountId, ct))) return null;
        if (allowChatPrefill)
            await TryResendAsync(chat, organizationId, occurredAtUtc, nowUtc, location: null, card, sourceAccountId: source.OriginalUserId, ct);
        return WhatsAppChatMessage.InboundSharedContact(chat.Id, source.Wamid, WhatsAppFlowLocationPayload.Write(card),
            occurredAtUtc, source.OriginalUserId);
    }

    internal Task<Guid?> RecordLocationAsync(WhatsAppChat chat, Guid organizationId, DateTime occurredAtUtc, DateTime nowUtc,
        WhatsAppSharedLocation location, Guid? locationAccountId, CancellationToken ct) =>
        TryResendAsync(chat, organizationId, occurredAtUtc, nowUtc, location, contact: null, locationAccountId, ct);

    private async Task<Guid?> TryResendAsync(WhatsAppChat chat, Guid organizationId, DateTime occurredAtUtc,
        DateTime nowUtc, WhatsAppSharedLocation? location, WhatsAppSharedContact? contact, Guid? sourceAccountId, CancellationToken ct)
    {
        if (!await forms.IsAvailableAsync(ct)
            || await sessions.FindLatestOfferedForUpdateAsync(chat.Id, nowUtc, ct) is not { } previous
            || previous.SentAtUtc > occurredAtUtc
            || previous.LocationAccountId is { } previousAccount && sourceAccountId is { } current && previousAccount != current)
            return null;
        var verified = await issuer.VerifyChatPrefillResendAsync(chat, previous, ct);
        if (verified.IsFailure || verified.Value.Recipient.ContactId != previous.RecipientContactId
            || verified.Value.Recipient.UserId != previous.RecipientUserId
            || await forms.FindSendableByVersionAsync(verified.Value.Recipient, previous.VersionId, ct) is not { Problems.Count: 0 } form
            || form.Version.AppOnly || form.Version.PublishedWithoutNumber
            || await bindings.FindPublishedAsync(previous.VersionId, verified.Value.Channel.WabaId, ct) is not { } binding
            || binding.Id != previous.BindingId)
            return null;

        var stored = WhatsAppFlowPrefillPolicy.Read(previous.ProtectedPrefill, protector, organizationId);
        if (previous.ProtectedPrefill is not null && stored.Count == 0
            || WhatsAppChatPrefillPolicy.Restore(form.Version, stored) is not { } retained)
            return null;
        var retainedFields = stored.Select(value => value.FieldId).ToHashSet();
        var added = WhatsAppChatPrefillPolicy.ReadIncoming(form.Version, retainedFields, location, contact);
        var originalLocation = previous.ProtectedLocation;
        var newLocation = previous.LocationState == WhatsAppFlowLocationState.Skipped && location?.Point() is { } point
            && form.Version.Questions.FirstOrDefault(question => question.Type == StructuredQuestionType.Location) is { } field
                ? protector.Protect(WhatsAppFlowLocationPayload.Write(new WhatsAppCapturedLocation(field.FieldId, point)), organizationId)
                : null;
        if (added.Count == 0 && newLocation is null || previous.LocationState == WhatsAppFlowLocationState.Received
            && (originalLocation is null || protector.TryUnprotect(originalLocation, organizationId) is null)) return null;

        StructuredDocumentAttachment? attachment = null;
        if (previous.SourceAttachmentFieldId is { } attachmentField)
        {
            if (previous.SourceRef is not { } documentId || await FindAttachmentAsync(
                new(documentId, chat.Id, chat.ChannelId, previous.VersionId, attachmentField, verified.Value.Recipient), ct) is not { } original)
                return null;
            attachment = original;
        }
        var locationState = newLocation is null ? previous.LocationState : WhatsAppFlowLocationState.Received;
        var sourceAccount = previous.LocationAccountId ?? sourceAccountId;
        var replacement = new WhatsAppFlowReissue(previous.ExpiresAtUtc, locationState, newLocation ?? originalLocation, sourceAccount);
        var issued = await issuer.ReissueWithChatPrefillAsync(new(chat, verified.Value, previous.SentByUserId),
            new(previous, form, binding, [.. retained, .. added], retainedFields, attachment, replacement, newLocation is not null), ct);
        if (issued is not null && previous.SentByAssistant)
        {
            var action = WhatsAppAssistantAction.Decide(chat.Id, issued.SessionId, 0, nameof(ConversationActionKind.OfferForm),
                null, form.Version.DefinitionId, null, nowUtc, previous.SentByAgentId);
            if (previous.SourceRef is not null) action.SealDocumentProposalDelivery(issued.MessageId, issued.OutboxMessageId);
            else action.SealDelivery(issued.MessageId, issued.OutboxMessageId);
            actions.Add(action);
        }
        return issued?.SessionId;
    }

    private async Task<StructuredDocumentAttachment?> FindAttachmentAsync(StructuredDocumentResendSource source, CancellationToken ct)
    {
        foreach (var reader in documents)
            if (await reader.LockDocumentResendAttachmentAsync(source, ct) is { } attachment) return attachment;
        return null;
    }

    private async Task<bool> CanRetainAsync(Guid userId, CancellationToken ct)
    {
        var states = await users.LockDeletionStatesAsync([userId], ct);
        return states.IsSuccess && states.Value.Any(state => state.UserId == userId && !state.HasDeletionStarted);
    }
}
