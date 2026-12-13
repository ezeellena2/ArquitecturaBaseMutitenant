using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed class AssistantAudioAccessPolicy(ICurrentUser user, AssistantNoticePolicy notices, IAssistantAudioRepository audio,
    AssistantConversationReadPolicy conversations)
{
    internal async Task<Result<Guid>> AuthorizeAsync(CancellationToken ct)
    {
        if (user.Access != Access.Business || user.UserId is not { } viewer) return AssistantAudioErrors.NotFound;
        var authorization = await notices.CheckAcceptedAsync(notices.CurrentVersion, ct);
        return authorization.IsFailure ? authorization.Error : viewer;
    }

    internal async Task<Result<AssistantAudio>> FindOwnedAsync(Guid requestId, CancellationToken ct)
    {
        var authorized = await AuthorizeAsync(ct);
        if (authorized.IsFailure) return authorized.Error;
        var row = await audio.FindAsync(requestId, false, ct);
        if (row is null || row.OwnerUserId != authorized.Value) return AssistantAudioErrors.NotFound;
        if (row.ConversationId is { } conversation
            && (await conversations.InspectConversationAsync(authorized.Value, Access.Business, conversation, ct)).IsFailure)
            return AssistantAudioErrors.NotFound;
        return row;
    }
}
