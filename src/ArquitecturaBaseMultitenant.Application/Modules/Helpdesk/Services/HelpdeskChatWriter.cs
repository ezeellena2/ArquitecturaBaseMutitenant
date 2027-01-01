using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Reclama la entrada de Soporte dentro de la transacción del canal, sin hacer el alta en ese ámbito.</summary>
internal sealed class HelpdeskChatWriter(IHelpdeskChatRepository drafts, IHelpdeskChatSource source,
    IPayloadProtector protector, TimeProvider clock, HelpdeskChatReplyIssuer replies) : IServiceRequestIntake
{
    public bool IsAvailable => source.IsAvailable;

    public async Task<bool> TryAcceptAsync(ServiceRequestInput input, CancellationToken ct)
    {
        var chat = input.ChatId;
        if (await drafts.SeenAsync(chat, input.MessageId, ct)) return true;
        if (input.Start && !input.CanAdvance)
        {
            await GuideUnverifiedAsync(input, ct);
            return true;
        }
        var saved = await drafts.ReadAsync(chat, ct);
        if (saved is null && !input.Start && input.ReplyId?.StartsWith("sr:", StringComparison.Ordinal) != true)
            return false;
        if (!input.CanAdvance || !IsAvailable) return true;

        var prior = saved is null ? null : HelpdeskChatPolicy.Open(protector, chat, saved.MessageId, saved.ProtectedDraft);
        if (saved is not null && (prior is null || prior.ChannelId != input.ChannelId)) return true;
        if (prior?.Step == HelpdeskChatStep.Confirmed && prior.ExpiresAtUtc > clock.GetUtcNow().UtcDateTime)
        {
            if (!await drafts.CompletedAsync(chat, prior.Id, ct)) return true;
            if (!input.Start) return input.ReplyId?.StartsWith("sr:", StringComparison.Ordinal) == true;
        }

        var account = await source.ReadAsync(input.ChannelId, chat, ct);
        ct.ThrowIfCancellationRequested();
        if (!IsAvailable) return true;
        var now = clock.GetUtcNow().UtcDateTime;
        var next = Next(input, input.Start ? null : prior, account, now);
        if (next is not null)
        {
            await drafts.StageAsync(chat, next.UserId, input.MessageId, HelpdeskChatPolicy.Seal(protector, input.MessageId, next),
                next.ExpiresAtUtc, ct);
            await replies.EnqueueAsync(input, next.ExpiresAtUtc, ct);
        }
        return true;
    }

    private async Task GuideUnverifiedAsync(ServiceRequestInput input, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (IsAvailable && (input.UserId is null || input.MethodId is null || input.VerifiedAtUtc is null))
        {
            drafts.StageVerification(input.ChatId, input.MessageId);
            await replies.EnqueueAsync(input, null, ct);
        }
    }

    private HelpdeskChatDraft? Next(ServiceRequestInput input, HelpdeskChatDraft? prior, HelpdeskChatAccount? account, DateTime now)
    {
        if (input.OccurredAtUtc.Kind != DateTimeKind.Utc || input.OccurredAtUtc > now) return null;
        if (prior is not null && prior.ExpiresAtUtc <= now) return Fresh(HelpdeskChatStep.Expired);
        if (!input.Start && prior is null) return null;
        if (account is null || account.UserId != input.UserId || account.MethodId != input.MethodId
            || account.VerifiedAtUtc != input.VerifiedAtUtc || account.VerifiedAtUtc > input.OccurredAtUtc
            || account.VerifiedAtUtc.Kind != DateTimeKind.Utc || account.UserId == Guid.Empty || account.MethodId == Guid.Empty)
            return Fresh(prior is null ? HelpdeskChatStep.Verify : HelpdeskChatStep.Revoked);

        if (prior is null)
        {
            if (input.OccurredAtUtc.AddHours(24) <= now) return Fresh(HelpdeskChatStep.Expired);
            var start = Fresh(HelpdeskChatStep.Organization) with { ExpiresAtUtc = input.OccurredAtUtc.AddHours(24) };
            return account.Organizations.Count switch
            {
                0 => start with { Step = HelpdeskChatStep.None },
                1 => HelpdeskChatPolicy.Show(start with { Organization = account.Organizations[0] }, HelpdeskChatStep.Type, account),
                _ => HelpdeskChatPolicy.Show(start, HelpdeskChatStep.Organization, account),
            };
        }
        if (!HelpdeskChatPolicy.Owns(prior, account)) return Fresh(HelpdeskChatStep.Revoked);
        return Continue(input, prior, account);

        HelpdeskChatDraft Fresh(HelpdeskChatStep step) => new(Guid.NewGuid(), input.ChannelId, input.ChatId, input.UserId,
            input.MethodId, input.VerifiedAtUtc, now.AddHours(24), step);
    }

    private HelpdeskChatDraft? Continue(ServiceRequestInput input, HelpdeskChatDraft prior, HelpdeskChatAccount account)
    {
        if (input.ReplyId is { } token) return HelpdeskChatPolicy.Choose(prior, account, token);

        if (prior.Step == HelpdeskChatStep.Description && input is { ContentType: "text", EncryptedText: { } cipher })
        {
            var text = TextNormalizer.Clean(protector.TryUnprotect(cipher));
            if (text is not { Length: > 0 and <= TextLimits.LongText }) return prior;
            return HelpdeskChatPolicy.Show(prior with { Description = text }, HelpdeskChatStep.Privacy, account);
        }
        if (prior.Step == HelpdeskChatStep.Photos && input is
            {
                ContentType: "image", MediaId: { Length: > 0 } id,
                MediaMimeType: { } mime
            } && HelpdeskCapture.Types.Contains(mime, StringComparer.OrdinalIgnoreCase))
        {
            if (prior.Photos.Length >= HelpdeskChatPolicy.Limit(account)
                || prior.Photos.Any(photo => photo.MediaId == id || photo.Sha256 is { Length: > 0 } hash && hash == input.MediaSha256))
                return prior;
            return HelpdeskChatPolicy.Show(prior with { Photos = [.. prior.Photos, new(id, mime, input.MediaSha256)] },
                HelpdeskChatStep.Photos, account);
        }
        return null;
    }
}
