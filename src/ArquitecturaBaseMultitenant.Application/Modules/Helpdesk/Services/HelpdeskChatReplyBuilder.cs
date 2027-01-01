using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Vincula la respuesta al paso vigente y al mismo contacto, sin repetir el alta al revalidar.</summary>
internal sealed class HelpdeskChatReplyBuilder(IHelpdeskChatRepository drafts, IHelpdeskChatSource source,
    IPayloadProtector protector, TimeProvider clock) : IServiceRequestReplySource
{
    private readonly HelpdeskChatRequester _requester = new(drafts, source, protector, clock);

    public async Task<ServiceRequestReply?> PrepareAsync(ServiceRequestReplyKey key, ServiceRequestContact contact,
        string language, CancellationToken ct)
    {
        if (language is not ("es" or "en") || !source.IsAvailable) return null;
        var step = await ReadAsync(key, contact, ct);
        if (step is null) return null;
        var reply = await _requester.PrepareAsync(key.ChatId, key.MessageId, CultureInfo.GetCultureInfo(language), ct);
        if (reply is null) return null;
        return new(key, contact, reply.Text, reply.Options, step.Value.Draft?.ExpiresAtUtc);
    }

    public async Task<bool> IsCurrentAsync(ServiceRequestReply reply, CancellationToken ct)
    {
        var step = await ReadAsync(reply.Key, reply.Contact, ct);
        if (step is null || !source.IsAvailable) return false;
        if (step.Value.Draft is not { } draft) return reply.Options.Count == 0 && reply.ExpiresAtUtc is null;
        if (draft.ExpiresAtUtc != reply.ExpiresAtUtc) return false;
        if (draft.Step is HelpdeskChatStep.Verify or HelpdeskChatStep.Expired or HelpdeskChatStep.Revoked)
            return reply.Options.Count == 0;
        return await _requester.CurrentAsync(draft, step.Value.Checkpoint!, ct) is not null;
    }

    private async Task<(HelpdeskChatDraft? Draft, HelpdeskChatCheckpoint? Checkpoint)?> ReadAsync(
        ServiceRequestReplyKey key, ServiceRequestContact contact, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (contact.ChannelId == Guid.Empty) return null;
        if (contact is { UserId: null, MethodId: null, VerifiedAtUtc: null })
            return await drafts.IsVerificationAsync(key.ChatId, key.MessageId, ct) ? (null, null) : null;
        if (contact.UserId is null || contact.MethodId is null || contact.VerifiedAtUtc is null) return null;
        var checkpoint = await drafts.ReadAsync(key.ChatId, ct);
        if (checkpoint?.MessageId != key.MessageId) return null;
        var draft = HelpdeskChatPolicy.Open(protector, key.ChatId, key.MessageId, checkpoint.ProtectedDraft);
        if (draft is null || draft.ChannelId != contact.ChannelId || draft.UserId != contact.UserId
            || draft.MethodId != contact.MethodId || draft.VerifiedAtUtc != contact.VerifiedAtUtc
            || draft.ExpiresAtUtc <= clock.GetUtcNow().UtcDateTime) return null;
        return (draft, checkpoint);
    }
}
