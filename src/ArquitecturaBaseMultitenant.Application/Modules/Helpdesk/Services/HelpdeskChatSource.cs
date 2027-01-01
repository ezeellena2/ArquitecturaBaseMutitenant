using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Solo un borrador confirmado del chat de Plataforma puede entrar al ámbito de su titular.</summary>
internal sealed class HelpdeskChatSource(IHelpdeskChatChannel channel, IHelpdeskChatRepository drafts,
    IPayloadProtector protector, ITenantScope tenants, ILinkedAccountScope linked, TimeProvider clock) : IHelpdeskChatSource
{
    public bool IsAvailable => channel.IsAvailable;

    public async Task<HelpdeskChatAccount?> ReadAsync(Guid channelId, Guid chatId, CancellationToken ct)
    {
        if (!IsAvailable || channelId == Guid.Empty || chatId == Guid.Empty) return null;
        var route = await channel.ReadAsync(channelId, chatId, ct);
        var account = route?.PlatformAccountFor(channelId, chatId);
        ct.ThrowIfCancellationRequested();
        if (!IsAvailable || account is null || account.UserId == Guid.Empty || account.MethodId == Guid.Empty
            || account.VerifiedAtUtc.Kind != DateTimeKind.Utc || account.VerifiedAtUtc > clock.GetUtcNow().UtcDateTime
            || account.Organizations.Any(org => org.TenantId == Guid.Empty || org.PeriodId == Guid.Empty)) return null;
        return account;
    }

    public async Task<bool> SubmitOnceAsync(HelpdeskChatSubmission submission, CancellationToken ct)
    {
        var saved = await drafts.ReadAsync(submission.ChatId, ct);
        if (saved?.MessageId != submission.MessageId || submission.DraftId == Guid.Empty) return false;
        var draft = HelpdeskChatPolicy.Open(protector, submission.ChatId, saved.MessageId, saved.ProtectedDraft);
        if (draft is null || !Matches(draft, submission)) return false;
        var account = await ReadAsync(draft.ChannelId, draft.ChatId, ct);
        if (!HelpdeskChatPolicy.Owns(draft, account) || draft.ExpiresAtUtc <= clock.GetUtcNow().UtcDateTime
            || draft.Photos.Length > HelpdeskChatPolicy.Limit(account!)) return false;

        // Solo después de liberar la entrada. La organización procede del borrador sellado y de la lista vigente.
        using var tenant = tenants.Enter(submission.Organization.TenantId, TenantKind.Business);
        var order = submission with { Photos = draft.Photos };
        var result = await linked.RunForLinkedAccountAsync<HelpdeskChatOrderRequester, bool>(order.UserId,
            (requester, token) => requester.SubmitAsync(order, token), ct);
        ct.ThrowIfCancellationRequested();
        return result.IsSuccess && result.Value && IsAvailable;
    }

    private static bool Matches(HelpdeskChatDraft draft, HelpdeskChatSubmission order) =>
        draft.Step == HelpdeskChatStep.Confirmed && draft.Id == order.DraftId && draft.ChannelId == order.ChannelId
        && draft.UserId == order.UserId && draft.MethodId == order.MethodId && draft.VerifiedAtUtc == order.VerifiedAtUtc
        && draft.Organization == order.Organization && draft.ExpiresAtUtc == order.ExpiresAtUtc
        && draft.Type == order.Request.Type && draft.Description == order.Request.Description
        && draft.Visibility == order.Request.Visibility && order.Request.LastTraceId is null && order.Request.VideoGrantId is null
        && draft.Photos.SequenceEqual(order.Photos);
}
