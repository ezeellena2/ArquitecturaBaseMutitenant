using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppChatFileDurableContributor(ICurrentUser user, IWhatsAppChatUploadReader chats,
    WhatsAppAttendancePolicy attendance) : IDurableIdempotencyContributor
{
    internal const string ReferenceKind = "whatsapp:chat-file";
    public string Kind => ReferenceKind;

    public async Task<Result<IdempotentReplayResponse>> ReplayAsync(Guid targetId, CancellationToken ct)
    {
        if (user.UserId is not { } person || user.Access is not (Access.Business or Access.Platform)
            || await chats.FindAsync(user.Access == Access.Platform, targetId, ct) is not { } target
            || !await attendance.CanAttendAsync(person, target.Inbox, ct))
            return WhatsAppErrors.ConversationNotFound;
        return Response(targetId);
    }

    internal static IdempotentReplayResponse<WhatsAppChatAttachmentAcceptedResponse> Response(Guid messageId) =>
        IdempotentReplayResponse.Json(ReferenceKind, messageId, 202, new WhatsAppChatAttachmentAcceptedResponse(messageId));
}
